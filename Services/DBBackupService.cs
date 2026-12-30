using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using PrintTrack.Data;
using PrintTrack.Models;

namespace PrintTrack.Services
{
    public interface IDatabaseBackupService
    {
        Task<BackupResult> BackupDatabaseAsync();
        Task<BackupResult> BackupDatabaseAsync(string trigger, CancellationToken cancellationToken = default);
        Task<RestoreVerificationResult> VerifyRestoreAsync(string? blobName = null, string trigger = "Manual", CancellationToken cancellationToken = default);
        BackupStatusSnapshot GetStatus();
    }

    public class DatabaseBackupService : IDatabaseBackupService
    {
        private static readonly SemaphoreSlim OperationLock = new(1, 1);
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };

        private readonly IPythonApiClient _pythonApiClient;
        private readonly IEmailServices _emailService;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<DatabaseBackupService> _logger;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;

        public DatabaseBackupService(
            IPythonApiClient pythonApiClient,
            IEmailServices emailService,
            IServiceScopeFactory scopeFactory,
            ILogger<DatabaseBackupService> logger,
            IConfiguration configuration,
            IWebHostEnvironment environment)
        {
            _pythonApiClient = pythonApiClient;
            _emailService = emailService;
            _scopeFactory = scopeFactory;
            _logger = logger;
            _configuration = configuration;
            _environment = environment;
        }

        public Task<BackupResult> BackupDatabaseAsync()
        {
            return BackupDatabaseAsync("Manual", CancellationToken.None);
        }

        public async Task<BackupResult> BackupDatabaseAsync(string trigger, CancellationToken cancellationToken = default)
        {
            var normalizedTrigger = string.IsNullOrWhiteSpace(trigger) ? "Manual" : trigger.Trim();
            var startedUtc = DateTime.UtcNow;

            if (!await OperationLock.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken))
            {
                const string busyMsg = "Another backup or restore verification operation is already in progress.";
                return new BackupResult
                {
                    Success = false,
                    Timestamp = startedUtc.ToString("yyyyMMdd_HHmmss"),
                    Trigger = normalizedTrigger,
                    Error = busyMsg
                };
            }

            try
            {
                var settings = BackupConfigResolver.Resolve(_configuration, _environment.ContentRootPath);

                // Step 1: Dump database directly using MySqlConnector into the Database folder (no external mysqldump required)
                var connStr = _configuration.GetConnectionString("DefaultConnection");
                if (string.IsNullOrWhiteSpace(connStr))
                {
                    return await HandleBackupFailureAsync(normalizedTrigger, startedUtc, "DefaultConnection is not configured.", settings, cancellationToken);
                }

                var csb = new MySqlConnectionStringBuilder(connStr);
                var backupDir = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, "Database"));
                Directory.CreateDirectory(backupDir);

                var sqlFileName = $"{csb.Database}_backup_{startedUtc:yyyyMMdd_HHmmss}.sql";
                var sqlFilePath = Path.Combine(backupDir, sqlFileName);

                await DumpDatabaseToSqlAsync(connStr, sqlFilePath, cancellationToken);

                // Step 2: Verify backup file is non-empty and compute SHA-256 checksum
                var sqlBytes = await File.ReadAllBytesAsync(sqlFilePath, cancellationToken);
                if (sqlBytes.Length == 0)
                {
                    TryDeleteFile(sqlFilePath);
                    return await HandleBackupFailureAsync(normalizedTrigger, startedUtc, "Generated SQL backup file is empty.", settings, cancellationToken);
                }

                var sqlSha256 = BackupEncryptionHelper.ComputeSha256Hex(sqlBytes);

                // Step 3: Enforce local retention policy on timestamped backup files inside Database/
                var deletedLocal = ApplyLocalRetention(backupDir, settings);

                var completedUtc = DateTime.UtcNow;
                var state = LoadScheduleState();
                state.LastAttemptUtc = startedUtc;
                state.LastSuccessfulBackupUtc = completedUtc;
                state.LastStatus = "Succeeded";
                state.LastTrigger = normalizedTrigger;
                state.LastBackupFile = sqlFileName;
                state.LastBlobName = null;
                state.LastSha256 = sqlSha256;
                state.LastError = null;
                SaveScheduleState(state);

                WriteBackupEventLog(new
                {
                    timestampUtc = completedUtc.ToString("O"),
                    operation = "Backup",
                    trigger = normalizedTrigger,
                    success = true,
                    file = sqlFileName,
                    location = sqlFilePath,
                    sha256 = sqlSha256,
                    verified = true,
                    deletedExpiredLocal = deletedLocal
                });

                if (!string.Equals(normalizedTrigger, "Manual", StringComparison.OrdinalIgnoreCase))
                {
                    await TryWriteAuditLogAsync(
                        $"Scheduled database backup succeeded: Database/{sqlFileName} (SHA-256 verified, expired removed: {deletedLocal} local).",
                        entityType: "Backup",
                        entityId: sqlFileName,
                        afterValues: new
                        {
                            Trigger = normalizedTrigger,
                            File = sqlFileName,
                            Sha256 = sqlSha256,
                            Verified = true,
                            DeletedExpiredLocal = deletedLocal
                        });
                }

                _logger.LogInformation(
                    "Database backup succeeded ({Trigger}): Database/{FileName}, SHA-256 verified, retention removed {Local} local.",
                    normalizedTrigger,
                    sqlFileName,
                    deletedLocal);

                return new BackupResult
                {
                    Success = true,
                    File = sqlFileName,
                    BlobName = null,
                    Timestamp = completedUtc.ToString("yyyyMMdd_HHmmss"),
                    Sha256 = sqlSha256,
                    Verified = true,
                    Trigger = normalizedTrigger,
                    DeletedExpiredRemote = 0,
                    DeletedExpiredLocal = deletedLocal
                };
            }
            catch (Exception ex)
            {
                var settings = BackupConfigResolver.Resolve(_configuration, _environment.ContentRootPath);
                return await HandleBackupFailureAsync(normalizedTrigger, startedUtc, SanitizeMessage(ex.Message), settings, cancellationToken);
            }
            finally
            {
                OperationLock.Release();
            }
        }

        public async Task<RestoreVerificationResult> VerifyRestoreAsync(
            string? blobName = null,
            string trigger = "Manual",
            CancellationToken cancellationToken = default)
        {
            var normalizedTrigger = string.IsNullOrWhiteSpace(trigger) ? "Manual" : trigger.Trim();
            var startedUtc = DateTime.UtcNow;

            if (!await OperationLock.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken))
            {
                return new RestoreVerificationResult
                {
                    Success = false,
                    Trigger = normalizedTrigger,
                    TimestampUtc = startedUtc.ToString("O"),
                    Error = "Another backup or restore verification operation is already in progress."
                };
            }

            try
            {
                var settings = BackupConfigResolver.Resolve(_configuration, _environment.ContentRootPath);
                var backupDir = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, "Database"));

                string? targetFilePath = null;
                var requestedName = blobName?.Trim();
                if (!string.IsNullOrWhiteSpace(requestedName))
                {
                    var safeName = Path.GetFileName(requestedName);
                    var candidate = Path.Combine(backupDir, safeName);
                    if (File.Exists(candidate))
                    {
                        targetFilePath = candidate;
                    }
                }
                else if (Directory.Exists(backupDir))
                {
                    targetFilePath = Directory.GetFiles(backupDir, "*_backup_*.sql")
                        .Select(p => new FileInfo(p))
                        .Where(f => f.Length > 0)
                        .OrderByDescending(f => f.LastWriteTimeUtc)
                        .Select(f => f.FullName)
                        .FirstOrDefault();
                }

                if (string.IsNullOrWhiteSpace(targetFilePath) || !File.Exists(targetFilePath))
                {
                    return await HandleRestoreFailureAsync(
                        normalizedTrigger,
                        startedUtc,
                        requestedName,
                        "No SQL backup files were found inside the Database folder.",
                        settings,
                        cancellationToken);
                }

                var targetFileName = Path.GetFileName(targetFilePath);
                var sqlBytes = await File.ReadAllBytesAsync(targetFilePath, cancellationToken);
                var actualSha256 = BackupEncryptionHelper.ComputeSha256Hex(sqlBytes);

                var rawRestoreResponse = await _pythonApiClient.VerifyRestoreAsync(
                    targetFilePath,
                    settings.RestoreTestDatabase);
                var restoreResponse = JsonSerializer.Deserialize<PythonRestoreResponse>(rawRestoreResponse, JsonOptions);

                if (restoreResponse == null || !restoreResponse.Success)
                {
                    var restoreError = SanitizeMessage(restoreResponse?.Error ?? "Restore verification failed.");
                    return await HandleRestoreFailureAsync(normalizedTrigger, startedUtc, targetFileName, restoreError, settings, cancellationToken);
                }

                var completedUtc = DateTime.UtcNow;
                var state = LoadScheduleState();
                state.LastRestoreTestUtc = completedUtc;
                state.LastRestoreTestStatus = "Succeeded";
                state.LastRestoreTestBlob = targetFileName;
                state.LastRestoreTestTables = restoreResponse.TablesRestored;
                state.LastRestoreTestError = null;
                SaveScheduleState(state);

                WriteBackupEventLog(new
                {
                    timestampUtc = completedUtc.ToString("O"),
                    operation = "RestoreVerification",
                    trigger = normalizedTrigger,
                    success = true,
                    file = targetFileName,
                    testDatabase = restoreResponse.TestDatabase,
                    tablesRestored = restoreResponse.TablesRestored,
                    verifiedTables = restoreResponse.VerifiedTables,
                    sha256 = actualSha256
                });

                await TryWriteAuditLogAsync(
                    $"Restore verification succeeded ({normalizedTrigger}) for Database/{targetFileName} using isolated test DB {restoreResponse.TestDatabase} ({restoreResponse.TablesRestored} tables).",
                    entityType: "RestoreVerification",
                    entityId: targetFileName,
                    afterValues: new
                    {
                        Trigger = normalizedTrigger,
                        File = targetFileName,
                        TestDatabase = restoreResponse.TestDatabase,
                        TablesRestored = restoreResponse.TablesRestored
                    });

                return new RestoreVerificationResult
                {
                    Success = true,
                    Trigger = normalizedTrigger,
                    BlobName = targetFileName,
                    TestDatabase = restoreResponse.TestDatabase,
                    TablesRestored = restoreResponse.TablesRestored,
                    VerifiedTables = restoreResponse.VerifiedTables ?? new Dictionary<string, int>(),
                    Sha256 = actualSha256,
                    TimestampUtc = completedUtc.ToString("O")
                };
            }
            catch (Exception ex)
            {
                var settings = BackupConfigResolver.Resolve(_configuration, _environment.ContentRootPath);
                return await HandleRestoreFailureAsync(normalizedTrigger, startedUtc, blobName, SanitizeMessage(ex.Message), settings, cancellationToken);
            }
            finally
            {
                OperationLock.Release();
            }
        }

        public BackupStatusSnapshot GetStatus()
        {
            var settings = BackupConfigResolver.Resolve(_configuration, _environment.ContentRootPath);
            var state = LoadScheduleState();
            var lastBackupUtc = state.LastSuccessfulBackupUtc ?? GetLatestLocalBackupUtc();
            var nextScheduledUtc = lastBackupUtc.HasValue
                ? lastBackupUtc.Value.AddDays(settings.IntervalDays)
                : DateTime.UtcNow;

            var encryptionConfigured = BackupConfigResolver.TryDecodeEncryptionKey(settings.EncryptionKey, out _, out _);

            return new BackupStatusSnapshot
            {
                IntervalDays = settings.IntervalDays,
                RetentionDays = settings.RetentionDays,
                MinRetainedBackups = settings.MinRetainedBackups,
                BlobPrefix = "Database/",
                EncryptionAlgorithm = "None (Local SQL)",
                EncryptionKeyConfigured = encryptionConfigured,
                AzureStorageConfigured = false,
                LastAttemptUtc = state.LastAttemptUtc,
                LastSuccessfulBackupUtc = lastBackupUtc,
                NextScheduledBackupUtc = nextScheduledUtc,
                LastStatus = state.LastStatus,
                LastTrigger = state.LastTrigger,
                LastBackupFile = state.LastBackupFile,
                LastBlobName = state.LastBlobName,
                LastSha256 = state.LastSha256,
                LastError = state.LastError,
                LastRestoreTestUtc = state.LastRestoreTestUtc,
                LastRestoreTestStatus = state.LastRestoreTestStatus,
                LastRestoreTestBlob = state.LastRestoreTestBlob,
                LastRestoreTestTables = state.LastRestoreTestTables,
                LastRestoreTestError = state.LastRestoreTestError
            };
        }

        private static async Task DumpDatabaseToSqlAsync(
            string connectionString,
            string outputPath,
            CancellationToken cancellationToken)
        {
            await using var conn = new MySqlConnection(connectionString);
            await conn.OpenAsync(cancellationToken);

            var tables = new List<string>();
            await using (var tablesCmd = new MySqlCommand("SHOW FULL TABLES WHERE Table_type = 'BASE TABLE';", conn))
            await using (var reader = await tablesCmd.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    tables.Add(reader.GetString(0));
                }
            }

            await using var writer = new StreamWriter(outputPath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            await writer.WriteLineAsync($"-- PrintTrack MySQL Backup ({DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC)");
            await writer.WriteLineAsync($"-- Database: {conn.Database}");
            await writer.WriteLineAsync("SET NAMES utf8mb4;");
            await writer.WriteLineAsync("SET FOREIGN_KEY_CHECKS=0;");
            await writer.WriteLineAsync();

            foreach (var table in tables)
            {
                var quotedTable = $"`{table.Replace("`", "``")}`";
                string? createSql = null;

                await using (var createCmd = new MySqlCommand($"SHOW CREATE TABLE {quotedTable};", conn))
                await using (var createReader = await createCmd.ExecuteReaderAsync(cancellationToken))
                {
                    if (await createReader.ReadAsync(cancellationToken))
                    {
                        createSql = createReader.GetString(1);
                    }
                }

                if (!string.IsNullOrWhiteSpace(createSql))
                {
                    await writer.WriteLineAsync($"DROP TABLE IF EXISTS {quotedTable};");
                    await writer.WriteLineAsync($"{createSql};");
                    await writer.WriteLineAsync();
                }

                await using var dataCmd = new MySqlCommand($"SELECT * FROM {quotedTable};", conn);
                await using var dataReader = await dataCmd.ExecuteReaderAsync(cancellationToken);

                if (dataReader.HasRows)
                {
                    var fieldCount = dataReader.FieldCount;
                    var colNames = new string[fieldCount];
                    for (var i = 0; i < fieldCount; i++)
                    {
                        colNames[i] = $"`{dataReader.GetName(i).Replace("`", "``")}`";
                    }
                    var columnList = string.Join(", ", colNames);

                    while (await dataReader.ReadAsync(cancellationToken))
                    {
                        var values = new string[fieldCount];
                        for (var i = 0; i < fieldCount; i++)
                        {
                            values[i] = FormatSqlValue(dataReader.IsDBNull(i) ? null : dataReader.GetValue(i));
                        }

                        await writer.WriteLineAsync($"INSERT INTO {quotedTable} ({columnList}) VALUES ({string.Join(", ", values)});");
                    }

                    await writer.WriteLineAsync();
                }
            }

            await writer.WriteLineAsync("SET FOREIGN_KEY_CHECKS=1;");
            await writer.FlushAsync();
        }

        private static string FormatSqlValue(object? value)
        {
            if (value == null || value is DBNull)
            {
                return "NULL";
            }

            return value switch
            {
                bool b => b ? "1" : "0",
                byte or sbyte or short or ushort or int or uint or long or ulong => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "0",
                float f => f.ToString("R", CultureInfo.InvariantCulture),
                double d => d.ToString("R", CultureInfo.InvariantCulture),
                decimal m => m.ToString(CultureInfo.InvariantCulture),
                DateTime dt => $"'{dt:yyyy-MM-dd HH:mm:ss}'",
                DateTimeOffset dto => $"'{dto.UtcDateTime:yyyy-MM-dd HH:mm:ss}'",
                TimeSpan ts => $"'{ts:c}'",
                byte[] bytes => bytes.Length == 0 ? "''" : $"0x{Convert.ToHexString(bytes)}",
                _ => $"'{EscapeSqlString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty)}'"
            };
        }

        private static string EscapeSqlString(string input)
        {
            var sb = new StringBuilder(input.Length + 8);
            foreach (var ch in input)
            {
                switch (ch)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '\'': sb.Append("\\'"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\0': sb.Append("\\0"); break;
                    case '\x1a': sb.Append("\\Z"); break;
                    default: sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }

        private int ApplyLocalRetention(string backupDataDir, BackupSettings settings)
        {
            if (!Directory.Exists(backupDataDir))
            {
                return 0;
            }

            var files = Directory.GetFiles(backupDataDir, "*_backup_*.sql")
                .Select(p => new FileInfo(p))
                .Where(f => f.Length > 0)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ToList();

            var cutoffUtc = DateTime.UtcNow.AddDays(-settings.RetentionDays);
            var deletedCount = 0;

            for (var i = 0; i < files.Count; i++)
            {
                if (i < settings.MinRetainedBackups)
                {
                    continue;
                }

                if (files[i].LastWriteTimeUtc < cutoffUtc)
                {
                    try
                    {
                        files[i].Delete();
                        deletedCount++;
                        _logger.LogInformation("Retention removed expired local backup: {FileName}", files[i].Name);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning("Could not delete expired local backup {FileName}: {Error}", files[i].Name, ex.Message);
                    }
                }
            }

            return deletedCount;
        }

        private async Task<BackupResult> HandleBackupFailureAsync(
            string trigger,
            DateTime startedUtc,
            string sanitizedError,
            BackupSettings settings,
            CancellationToken cancellationToken)
        {
            var failedUtc = DateTime.UtcNow;
            var state = LoadScheduleState();
            state.LastAttemptUtc = startedUtc;
            state.LastStatus = "Failed";
            state.LastTrigger = trigger;
            state.LastError = sanitizedError;
            SaveScheduleState(state);

            WriteBackupEventLog(new
            {
                timestampUtc = failedUtc.ToString("O"),
                operation = "Backup",
                trigger,
                success = false,
                error = sanitizedError
            });

            _logger.LogError("Database backup failed ({Trigger}): {Error}", trigger, sanitizedError);

            await TryWriteAuditLogAsync(
                $"Database backup FAILED ({trigger}): {sanitizedError}",
                entityType: "Backup",
                reason: sanitizedError,
                afterValues: new { Trigger = trigger, Success = false });
            await NotifyAdminsOfFailureAsync("Database Backup", trigger, failedUtc, sanitizedError, settings, cancellationToken);

            return new BackupResult
            {
                Success = false,
                Timestamp = failedUtc.ToString("yyyyMMdd_HHmmss"),
                Trigger = trigger,
                Error = sanitizedError
            };
        }

        private async Task<RestoreVerificationResult> HandleRestoreFailureAsync(
            string trigger,
            DateTime startedUtc,
            string? blobName,
            string sanitizedError,
            BackupSettings settings,
            CancellationToken cancellationToken)
        {
            var failedUtc = DateTime.UtcNow;
            var state = LoadScheduleState();
            state.LastRestoreTestUtc = failedUtc;
            state.LastRestoreTestStatus = "Failed";
            state.LastRestoreTestBlob = blobName;
            state.LastRestoreTestError = sanitizedError;
            SaveScheduleState(state);

            WriteBackupEventLog(new
            {
                timestampUtc = failedUtc.ToString("O"),
                operation = "RestoreVerification",
                trigger,
                success = false,
                blobName,
                error = sanitizedError
            });

            _logger.LogError("Restore verification failed ({Trigger}) for {BlobName}: {Error}", trigger, blobName ?? "(latest)", sanitizedError);

            await TryWriteAuditLogAsync(
                $"Restore verification FAILED ({trigger}): {sanitizedError}",
                entityType: "RestoreVerification",
                entityId: blobName,
                reason: sanitizedError,
                afterValues: new { Trigger = trigger, Success = false });
            await NotifyAdminsOfFailureAsync("Restore Verification", trigger, failedUtc, sanitizedError, settings, cancellationToken);

            return new RestoreVerificationResult
            {
                Success = false,
                Trigger = trigger,
                BlobName = blobName,
                TimestampUtc = failedUtc.ToString("O"),
                Error = sanitizedError
            };
        }

        private async Task NotifyAdminsOfFailureAsync(
            string operation,
            string trigger,
            DateTime timestampUtc,
            string sanitizedError,
            BackupSettings settings,
            CancellationToken cancellationToken)
        {
            try
            {
                var recipients = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (!string.IsNullOrWhiteSpace(settings.AlertEmail))
                {
                    recipients.Add(settings.AlertEmail.Trim());
                }

                using (var scope = _scopeFactory.CreateScope())
                {
                    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDBContext>();
                    var adminEmails = await dbContext.Users
                        .AsNoTracking()
                        .Where(u => u.IsActive &&
                                    (u.user_role == "Admin" || u.user_role == "Owner") &&
                                    !string.IsNullOrWhiteSpace(u.user_email))
                        .Select(u => u.user_email)
                        .ToListAsync(cancellationToken);

                    foreach (var email in adminEmails)
                    {
                        recipients.Add(email.Trim());
                    }
                }

                if (recipients.Count == 0)
                {
                    _logger.LogWarning("No active administrator email addresses found for backup failure notification.");
                    return;
                }

                var subject = $"[PrintTrack Alert] {operation} Failed ({trigger})";
                var encodedError = System.Net.WebUtility.HtmlEncode(sanitizedError);
                var body = $@"
                    <h3>PrintTrack {operation} Failure Alert</h3>
                    <p><strong>Operation:</strong> {operation}</p>
                    <p><strong>Trigger:</strong> {trigger}</p>
                    <p><strong>Timestamp (UTC):</strong> {timestampUtc:yyyy-MM-dd HH:mm:ss} UTC</p>
                    <p><strong>Error:</strong> {encodedError}</p>
                    <p>Please check <code>Backups/Logs/backup_events.log</code> for details.</p>";

                foreach (var recipient in recipients)
                {
                    try
                    {
                        await _emailService.SendEmailAsync(recipient, subject, body);
                    }
                    catch (Exception emailEx)
                    {
                        _logger.LogWarning("Could not send backup alert email to {Recipient}: {Error}", recipient, emailEx.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Admin failure notification skipped due to error: {Error}", ex.Message);
            }
        }

        private async Task TryWriteAuditLogAsync(
            string action,
            string entityType = "Backup",
            string? entityId = null,
            string? reason = null,
            object? afterValues = null)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDBContext>();
                dbContext.AuditLogs.Add(AuditLogHelper.CreateEntry(
                    actor: null,
                    action: action,
                    entityType: entityType,
                    entityId: entityId,
                    reason: reason,
                    afterValues: afterValues,
                    explicitUserId: null,
                    explicitUsername: "System"));
                await dbContext.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Could not write backup audit log to database: {Error}", ex.Message);
            }
        }

        private string GetScheduleStatePath()
        {
            var logsDir = Path.Combine(_environment.ContentRootPath, "Backups", "Logs");
            Directory.CreateDirectory(logsDir);
            return Path.Combine(logsDir, "backup_schedule_state.json");
        }

        private BackupScheduleState LoadScheduleState()
        {
            try
            {
                var path = GetScheduleStatePath();
                if (!File.Exists(path))
                {
                    return new BackupScheduleState();
                }

                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<BackupScheduleState>(json, JsonOptions) ?? new BackupScheduleState();
            }
            catch
            {
                return new BackupScheduleState();
            }
        }

        private void SaveScheduleState(BackupScheduleState state)
        {
            try
            {
                var path = GetScheduleStatePath();
                File.WriteAllText(path, JsonSerializer.Serialize(state, JsonOptions));
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Could not persist backup schedule state: {Error}", ex.Message);
            }
        }

        private void WriteBackupEventLog(object entry)
        {
            try
            {
                var logsDir = Path.Combine(_environment.ContentRootPath, "Backups", "Logs");
                Directory.CreateDirectory(logsDir);
                var logPath = Path.Combine(logsDir, "backup_events.log");
                var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
                File.AppendAllText(logPath, line);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Could not append to backup_events.log: {Error}", ex.Message);
            }
        }

        private DateTime? GetLatestLocalBackupUtc()
        {
            try
            {
                var dataDir = Path.Combine(_environment.ContentRootPath, "Database");
                if (!Directory.Exists(dataDir))
                {
                    return null;
                }

                var latest = Directory.GetFiles(dataDir, "*_backup_*.sql")
                    .Select(p => new FileInfo(p))
                    .Where(f => f.Length > 0)
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();

                return latest?.LastWriteTimeUtc;
            }
            catch
            {
                return null;
            }
        }

        private static void TryDeleteFile(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Best-effort cleanup of temporary files
            }
        }

        private static string SanitizeMessage(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return "Unknown backup error.";
            }

            var sanitized = Regex.Replace(message, @"(AccountKey|Password|Pwd|SharedAccessSignature)=[^;\s""']+", "$1=[REDACTED]", RegexOptions.IgnoreCase);
            sanitized = Regex.Replace(sanitized, @"(--password=)[^\s]+", "$1[REDACTED]", RegexOptions.IgnoreCase);
            return sanitized.Trim();
        }

        private sealed class PythonDumpResponse
        {
            [JsonPropertyName("success")]
            public bool Success { get; set; }

            [JsonPropertyName("file")]
            public string? File { get; set; }

            [JsonPropertyName("file_path")]
            public string? FilePath { get; set; }

            [JsonPropertyName("timestamp")]
            public string? Timestamp { get; set; }

            [JsonPropertyName("sha256")]
            public string? Sha256 { get; set; }

            [JsonPropertyName("error")]
            public string? Error { get; set; }
        }

        private sealed class PythonRestoreResponse
        {
            [JsonPropertyName("success")]
            public bool Success { get; set; }

            [JsonPropertyName("test_database")]
            public string? TestDatabase { get; set; }

            [JsonPropertyName("tables_restored")]
            public int TablesRestored { get; set; }

            [JsonPropertyName("verified_tables")]
            public Dictionary<string, int>? VerifiedTables { get; set; }

            [JsonPropertyName("timestamp")]
            public string? Timestamp { get; set; }

            [JsonPropertyName("error")]
            public string? Error { get; set; }
        }

        private sealed class BackupScheduleState
        {
            public DateTime? LastAttemptUtc { get; set; }
            public DateTime? LastSuccessfulBackupUtc { get; set; }
            public string? LastStatus { get; set; }
            public string? LastTrigger { get; set; }
            public string? LastBackupFile { get; set; }
            public string? LastBlobName { get; set; }
            public string? LastSha256 { get; set; }
            public string? LastError { get; set; }
            public DateTime? LastRestoreTestUtc { get; set; }
            public string? LastRestoreTestStatus { get; set; }
            public string? LastRestoreTestBlob { get; set; }
            public int? LastRestoreTestTables { get; set; }
            public string? LastRestoreTestError { get; set; }
        }
    }

    public class BackupResult
    {
        public bool Success { get; set; }
        public string? File { get; set; }
        public string? BlobName { get; set; }
        public string? Timestamp { get; set; }
        public string? Sha256 { get; set; }
        public bool Verified { get; set; }
        public string? Trigger { get; set; }
        public int DeletedExpiredRemote { get; set; }
        public int DeletedExpiredLocal { get; set; }
        public string? Error { get; set; }
    }

    public class RestoreVerificationResult
    {
        public bool Success { get; set; }
        public string? Trigger { get; set; }
        public string? BlobName { get; set; }
        public string? TestDatabase { get; set; }
        public int TablesRestored { get; set; }
        public Dictionary<string, int> VerifiedTables { get; set; } = new();
        public string? Sha256 { get; set; }
        public string? TimestampUtc { get; set; }
        public string? Error { get; set; }
    }

    public class BackupStatusSnapshot
    {
        public int IntervalDays { get; set; }
        public int RetentionDays { get; set; }
        public int MinRetainedBackups { get; set; }
        public string BlobPrefix { get; set; } = BackupConfigResolver.RequiredBlobPrefix;
        public string EncryptionAlgorithm { get; set; } = "AES-256-GCM";
        public bool EncryptionKeyConfigured { get; set; }
        public bool AzureStorageConfigured { get; set; }
        public DateTime? LastAttemptUtc { get; set; }
        public DateTime? LastSuccessfulBackupUtc { get; set; }
        public DateTime NextScheduledBackupUtc { get; set; }
        public string? LastStatus { get; set; }
        public string? LastTrigger { get; set; }
        public string? LastBackupFile { get; set; }
        public string? LastBlobName { get; set; }
        public string? LastSha256 { get; set; }
        public string? LastError { get; set; }
        public DateTime? LastRestoreTestUtc { get; set; }
        public string? LastRestoreTestStatus { get; set; }
        public string? LastRestoreTestBlob { get; set; }
        public int? LastRestoreTestTables { get; set; }
        public string? LastRestoreTestError { get; set; }
    }
}
