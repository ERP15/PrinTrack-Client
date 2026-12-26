using System.Diagnostics;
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
        private readonly AzureBlobBackupClient _azureBlobClient;
        private readonly IEmailServices _emailService;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<DatabaseBackupService> _logger;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;

        public DatabaseBackupService(
            IPythonApiClient pythonApiClient,
            AzureBlobBackupClient azureBlobClient,
            IEmailServices emailService,
            IServiceScopeFactory scopeFactory,
            ILogger<DatabaseBackupService> logger,
            IConfiguration configuration,
            IWebHostEnvironment environment)
        {
            _pythonApiClient = pythonApiClient;
            _azureBlobClient = azureBlobClient;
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

            string? tempPlaintextPath = null;
            try
            {
                var settings = BackupConfigResolver.Resolve(_configuration, _environment.ContentRootPath);

                if (!BackupConfigResolver.TryDecodeEncryptionKey(settings.EncryptionKey, out var encryptionKey, out var keyError))
                {
                    return await HandleBackupFailureAsync(normalizedTrigger, startedUtc, keyError, settings, cancellationToken);
                }

                if (string.IsNullOrWhiteSpace(settings.AzureStorageConnectionString) ||
                    string.IsNullOrWhiteSpace(settings.AzureStorageContainer))
                {
                    const string azureConfigError = "Azure Blob Storage is not configured. Set AZURE_STORAGE_CONNECTION_STRING and AZURE_STORAGE_CONTAINER.";
                    return await HandleBackupFailureAsync(normalizedTrigger, startedUtc, azureConfigError, settings, cancellationToken);
                }

                             // Step 1: Dump database directly using DefaultConnection (works on both Azure & local)
             var connStr = _configuration.GetConnectionString("DefaultConnection");
             if (string.IsNullOrWhiteSpace(connStr))
             {
                 return await HandleBackupFailureAsync(normalizedTrigger, startedUtc, "DefaultConnection is not configured.", settings, cancellationToken);
             }

             var csb = new MySqlConnectionStringBuilder(connStr);
             var backupDataDir = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, "Backups", "data"));
             Directory.CreateDirectory(backupDataDir);

             var sqlFileName = $"{csb.Database}_backup_{startedUtc:yyyyMMdd_HHmmss}.sql";
             var sqlFilePath = Path.Combine(backupDataDir, sqlFileName);

             var psi = new ProcessStartInfo
             {
                 FileName = "mysqldump",
                 RedirectStandardOutput = true,
                 RedirectStandardError = true,
                 UseShellExecute = false,
                 CreateNoWindow = true
             };
             psi.ArgumentList.Add($"--host={csb.Server}");
             psi.ArgumentList.Add($"--port={csb.Port}");
             psi.ArgumentList.Add($"--user={csb.UserID}");
             if (csb.SslMode != MySqlSslMode.None)
             {
                 psi.ArgumentList.Add("--ssl-mode=REQUIRED");
             }
             psi.ArgumentList.Add("--single-transaction");
             psi.ArgumentList.Add("--routines");
             psi.ArgumentList.Add("--triggers");
             psi.ArgumentList.Add("--column-statistics=0");
             psi.ArgumentList.Add(csb.Database);
             psi.Environment["MYSQL_PWD"] = csb.Password;

             using (var proc = Process.Start(psi)!)
             {
                 await using (var fs = File.Create(sqlFilePath))
                 {
                     await proc.StandardOutput.BaseStream.CopyToAsync(fs, cancellationToken);
                 }
                 var stderr = await proc.StandardError.ReadToEndAsync(cancellationToken);
                 await proc.WaitForExitAsync(cancellationToken);

                 if (proc.ExitCode != 0)
                 {
                     return await HandleBackupFailureAsync(
                         normalizedTrigger,
                         startedUtc,
                         SanitizeMessage($"mysqldump failed (exit {proc.ExitCode}): {stderr}"),
                         settings,
                         cancellationToken);
                 }
             }

             tempPlaintextPath = sqlFilePath;

                // Step 2: Encrypt backup file with AES-256-GCM before uploading
                var plaintextBytes = await File.ReadAllBytesAsync(sqlFilePath, cancellationToken);
                if (plaintextBytes.Length == 0)
                {
                    return await HandleBackupFailureAsync(normalizedTrigger, startedUtc, "Generated SQL backup file is empty.", settings, cancellationToken);
                }

                var plaintextSha256 = BackupEncryptionHelper.ComputeSha256Hex(plaintextBytes);
                var encryptedBytes = BackupEncryptionHelper.Encrypt(plaintextBytes, encryptionKey);
                var encryptedSha256 = BackupEncryptionHelper.ComputeSha256Hex(encryptedBytes);

                var encryptedFileName = $"{sqlFileName}.enc";
                var encryptedFilePath = Path.Combine(backupDataDir, encryptedFileName);
                await File.WriteAllBytesAsync(encryptedFilePath, encryptedBytes, cancellationToken);

                // Step 3: Upload encrypted backup to private Azure Blob Storage under database-backups/
                var blobName = $"{BackupConfigResolver.RequiredBlobPrefix}{encryptedFileName}";
                await _azureBlobClient.UploadEncryptedBackupAsync(
                    settings.AzureStorageConnectionString,
                    settings.AzureStorageContainer,
                    blobName,
                    encryptedBytes,
                    encryptedSha256,
                    plaintextSha256,
                    startedUtc,
                    cancellationToken);

                // Step 4: Verify uploaded backup integrity (download + SHA-256 + AES-GCM decryption check)
                var downloaded = await _azureBlobClient.DownloadBlobAsync(
                    settings.AzureStorageConnectionString,
                    settings.AzureStorageContainer,
                    blobName,
                    cancellationToken);

                var checksumMatches = string.Equals(downloaded.ActualSha256, encryptedSha256, StringComparison.OrdinalIgnoreCase) &&
                                      string.Equals(downloaded.MetadataSha256, encryptedSha256, StringComparison.OrdinalIgnoreCase);

                if (!checksumMatches)
                {
                    await SafeDeleteCorruptedBlobAsync(settings.AzureStorageConnectionString, settings.AzureStorageContainer, blobName, cancellationToken);
                    return await HandleBackupFailureAsync(
                        normalizedTrigger,
                        startedUtc,
                        "Uploaded backup failed SHA-256 integrity verification.",
                        settings,
                        cancellationToken);
                }

                var decryptedRoundTrip = BackupEncryptionHelper.Decrypt(downloaded.Data, encryptionKey);
                var decryptedSha256 = BackupEncryptionHelper.ComputeSha256Hex(decryptedRoundTrip);
                if (!string.Equals(decryptedSha256, plaintextSha256, StringComparison.OrdinalIgnoreCase))
                {
                    await SafeDeleteCorruptedBlobAsync(settings.AzureStorageConnectionString, settings.AzureStorageContainer, blobName, cancellationToken);
                    return await HandleBackupFailureAsync(
                        normalizedTrigger,
                        startedUtc,
                        "Uploaded backup failed decryption integrity verification.",
                        settings,
                        cancellationToken);
                }

                // Remove the newly created temporary plaintext SQL file now that encrypted copy is stored & verified
                TryDeleteFile(tempPlaintextPath);
                tempPlaintextPath = null;

                // Step 5: Enforce retention policy (Azure off-site + local) without deleting recent valid backups
                var deletedRemote = await ApplyRemoteRetentionAsync(settings, cancellationToken);
                var deletedLocal = ApplyLocalRetention(backupDataDir, settings);

                var completedUtc = DateTime.UtcNow;
                var state = LoadScheduleState();
                state.LastAttemptUtc = startedUtc;
                state.LastSuccessfulBackupUtc = completedUtc;
                state.LastStatus = "Succeeded";
                state.LastTrigger = normalizedTrigger;
                state.LastBackupFile = encryptedFileName;
                state.LastBlobName = blobName;
                state.LastSha256 = encryptedSha256;
                state.LastError = null;
                SaveScheduleState(state);

                WriteBackupEventLog(new
                {
                    timestampUtc = completedUtc.ToString("O"),
                    operation = "Backup",
                    trigger = normalizedTrigger,
                    success = true,
                    file = encryptedFileName,
                    blobName,
                    encryption = "AES-256-GCM",
                    sha256 = encryptedSha256,
                    verified = true,
                    deletedExpiredRemote = deletedRemote,
                    deletedExpiredLocal = deletedLocal
                });

                if (!string.Equals(normalizedTrigger, "Manual", StringComparison.OrdinalIgnoreCase))
                {
                    await TryWriteAuditLogAsync(
                        $"Scheduled database backup succeeded: {blobName} (SHA-256 verified, expired removed: {deletedRemote} remote / {deletedLocal} local).",
                        entityType: "Backup",
                        entityId: blobName,
                        afterValues: new
                        {
                            Trigger = normalizedTrigger,
                            File = encryptedFileName,
                            BlobName = blobName,
                            Sha256 = encryptedSha256,
                            Verified = true,
                            DeletedExpiredRemote = deletedRemote,
                            DeletedExpiredLocal = deletedLocal
                        });
                }

                _logger.LogInformation(
                    "Database backup succeeded ({Trigger}): {BlobName}, SHA-256 verified, retention removed {Remote} remote / {Local} local.",
                    normalizedTrigger,
                    blobName,
                    deletedRemote,
                    deletedLocal);

                return new BackupResult
                {
                    Success = true,
                    File = encryptedFileName,
                    BlobName = blobName,
                    Timestamp = completedUtc.ToString("yyyyMMdd_HHmmss"),
                    Sha256 = encryptedSha256,
                    Verified = true,
                    Trigger = normalizedTrigger,
                    DeletedExpiredRemote = deletedRemote,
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

            string? tempDecryptedSqlPath = null;
            try
            {
                var settings = BackupConfigResolver.Resolve(_configuration, _environment.ContentRootPath);

                if (!BackupConfigResolver.TryDecodeEncryptionKey(settings.EncryptionKey, out var encryptionKey, out var keyError))
                {
                    return await HandleRestoreFailureAsync(normalizedTrigger, startedUtc, blobName, keyError, settings, cancellationToken);
                }

                if (string.IsNullOrWhiteSpace(settings.AzureStorageConnectionString) ||
                    string.IsNullOrWhiteSpace(settings.AzureStorageContainer))
                {
                    const string azureError = "Azure Blob Storage is not configured. Set AZURE_STORAGE_CONNECTION_STRING and AZURE_STORAGE_CONTAINER.";
                    return await HandleRestoreFailureAsync(normalizedTrigger, startedUtc, blobName, azureError, settings, cancellationToken);
                }

                var targetBlob = blobName?.Trim();
                if (string.IsNullOrWhiteSpace(targetBlob))
                {
                    var blobs = await _azureBlobClient.ListBackupBlobsAsync(
                        settings.AzureStorageConnectionString,
                        settings.AzureStorageContainer,
                        BackupConfigResolver.RequiredBlobPrefix,
                        cancellationToken);

                    var latestBlob = blobs
                        .Where(b => b.Name.EndsWith(".sql.enc", StringComparison.OrdinalIgnoreCase) && b.ContentLength > 0)
                        .OrderByDescending(b => b.LastModifiedUtc)
                        .FirstOrDefault();

                    if (latestBlob == null)
                    {
                        return await HandleRestoreFailureAsync(
                            normalizedTrigger,
                            startedUtc,
                            null,
                            "No encrypted backup blobs were found under database-backups/ in Azure Blob Storage.",
                            settings,
                            cancellationToken);
                    }

                    targetBlob = latestBlob.Name;
                }

                // Step 1: Download encrypted backup from Azure and verify checksum
                var downloaded = await _azureBlobClient.DownloadBlobAsync(
                    settings.AzureStorageConnectionString,
                    settings.AzureStorageContainer,
                    targetBlob,
                    cancellationToken);

                if (!string.IsNullOrWhiteSpace(downloaded.MetadataSha256) &&
                    !string.Equals(downloaded.ActualSha256, downloaded.MetadataSha256, StringComparison.OrdinalIgnoreCase))
                {
                    return await HandleRestoreFailureAsync(
                        normalizedTrigger,
                        startedUtc,
                        targetBlob,
                        "Downloaded backup checksum does not match stored SHA-256 metadata.",
                        settings,
                        cancellationToken);
                }

                // Step 2: Decrypt and verify plaintext SHA-256
                var decryptedSqlBytes = BackupEncryptionHelper.Decrypt(downloaded.Data, encryptionKey);
                var decryptedSha256 = BackupEncryptionHelper.ComputeSha256Hex(decryptedSqlBytes);
                if (!string.IsNullOrWhiteSpace(downloaded.MetadataPlaintextSha256) &&
                    !string.Equals(decryptedSha256, downloaded.MetadataPlaintextSha256, StringComparison.OrdinalIgnoreCase))
                {
                    return await HandleRestoreFailureAsync(
                        normalizedTrigger,
                        startedUtc,
                        targetBlob,
                        "Decrypted SQL payload does not match stored plaintext SHA-256 metadata.",
                        settings,
                        cancellationToken);
                }

                // Step 3: Write decrypted SQL to a temporary file inside Backups/tmp for isolated test-DB restore
                var tmpDir = Path.Combine(_environment.ContentRootPath, "Backups", "tmp");
                Directory.CreateDirectory(tmpDir);
                tempDecryptedSqlPath = Path.Combine(tmpDir, $"restore_verify_{Guid.NewGuid():N}.sql");
                await File.WriteAllBytesAsync(tempDecryptedSqlPath, decryptedSqlBytes, cancellationToken);

                // Step 4: Restore into an isolated temporary MySQL test database (never overwrites live DB)
                var rawRestoreResponse = await _pythonApiClient.VerifyRestoreAsync(
                    tempDecryptedSqlPath,
                    settings.RestoreTestDatabase);
                var restoreResponse = JsonSerializer.Deserialize<PythonRestoreResponse>(rawRestoreResponse, JsonOptions);

                if (restoreResponse == null || !restoreResponse.Success)
                {
                    var restoreError = SanitizeMessage(restoreResponse?.Error ?? "Restore verification failed.");
                    return await HandleRestoreFailureAsync(normalizedTrigger, startedUtc, targetBlob, restoreError, settings, cancellationToken);
                }

                var completedUtc = DateTime.UtcNow;
                var state = LoadScheduleState();
                state.LastRestoreTestUtc = completedUtc;
                state.LastRestoreTestStatus = "Succeeded";
                state.LastRestoreTestBlob = targetBlob;
                state.LastRestoreTestTables = restoreResponse.TablesRestored;
                state.LastRestoreTestError = null;
                SaveScheduleState(state);

                WriteBackupEventLog(new
                {
                    timestampUtc = completedUtc.ToString("O"),
                    operation = "RestoreVerification",
                    trigger = normalizedTrigger,
                    success = true,
                    blobName = targetBlob,
                    testDatabase = restoreResponse.TestDatabase,
                    tablesRestored = restoreResponse.TablesRestored,
                    verifiedTables = restoreResponse.VerifiedTables,
                    sha256 = downloaded.ActualSha256
                });

                await TryWriteAuditLogAsync(
                    $"Restore verification succeeded ({normalizedTrigger}) for {targetBlob} using isolated test DB {restoreResponse.TestDatabase} ({restoreResponse.TablesRestored} tables).",
                    entityType: "RestoreVerification",
                    entityId: targetBlob,
                    afterValues: new
                    {
                        Trigger = normalizedTrigger,
                        BlobName = targetBlob,
                        TestDatabase = restoreResponse.TestDatabase,
                        TablesRestored = restoreResponse.TablesRestored
                    });

                _logger.LogInformation(
                    "Restore verification succeeded ({Trigger}) for {BlobName}: {TableCount} tables verified in isolated DB {TestDb}.",
                    normalizedTrigger,
                    targetBlob,
                    restoreResponse.TablesRestored,
                    restoreResponse.TestDatabase);

                return new RestoreVerificationResult
                {
                    Success = true,
                    Trigger = normalizedTrigger,
                    BlobName = targetBlob,
                    TestDatabase = restoreResponse.TestDatabase,
                    TablesRestored = restoreResponse.TablesRestored,
                    VerifiedTables = restoreResponse.VerifiedTables ?? new Dictionary<string, int>(),
                    Sha256 = downloaded.ActualSha256,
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
                TryDeleteFile(tempDecryptedSqlPath);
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
            var azureConfigured = !string.IsNullOrWhiteSpace(settings.AzureStorageConnectionString) &&
                                  !string.IsNullOrWhiteSpace(settings.AzureStorageContainer);

            return new BackupStatusSnapshot
            {
                IntervalDays = settings.IntervalDays,
                RetentionDays = settings.RetentionDays,
                MinRetainedBackups = settings.MinRetainedBackups,
                BlobPrefix = settings.BlobPrefix,
                EncryptionAlgorithm = "AES-256-GCM",
                EncryptionKeyConfigured = encryptionConfigured,
                AzureStorageConfigured = azureConfigured,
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

        private async Task<int> ApplyRemoteRetentionAsync(BackupSettings settings, CancellationToken cancellationToken)
        {
            var blobs = await _azureBlobClient.ListBackupBlobsAsync(
                settings.AzureStorageConnectionString!,
                settings.AzureStorageContainer!,
                BackupConfigResolver.RequiredBlobPrefix,
                cancellationToken);

            var validBackups = blobs
                .Where(b => b.Name.EndsWith(".sql.enc", StringComparison.OrdinalIgnoreCase) && b.ContentLength > 0)
                .OrderByDescending(b => b.LastModifiedUtc)
                .ToList();

            var cutoffUtc = DateTimeOffset.UtcNow.AddDays(-settings.RetentionDays);
            var deletedCount = 0;

            for (var i = 0; i < validBackups.Count; i++)
            {
                if (i < settings.MinRetainedBackups)
                {
                    continue;
                }

                var blob = validBackups[i];
                if (blob.LastModifiedUtc < cutoffUtc)
                {
                    await _azureBlobClient.DeleteBlobAsync(
                        settings.AzureStorageConnectionString!,
                        settings.AzureStorageContainer!,
                        blob.Name,
                        cancellationToken);
                    deletedCount++;
                    _logger.LogInformation("Retention removed expired Azure backup blob: {BlobName}", blob.Name);
                }
            }

            return deletedCount;
        }

        private int ApplyLocalRetention(string backupDataDir, BackupSettings settings)
        {
            if (!Directory.Exists(backupDataDir))
            {
                return 0;
            }

            var files = Directory.GetFiles(backupDataDir)
                .Select(p => new FileInfo(p))
                .Where(f => (f.Name.EndsWith(".sql.enc", StringComparison.OrdinalIgnoreCase) ||
                             f.Name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)) &&
                            f.Length > 0)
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

        private async Task SafeDeleteCorruptedBlobAsync(
            string connectionString,
            string containerName,
            string blobName,
            CancellationToken cancellationToken)
        {
            try
            {
                await _azureBlobClient.DeleteBlobAsync(connectionString, containerName, blobName, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Failed deleting unverified blob {BlobName}: {Error}", blobName, ex.Message);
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
                var dataDir = Path.Combine(_environment.ContentRootPath, "Backups", "data");
                if (!Directory.Exists(dataDir))
                {
                    return null;
                }

                var latest = Directory.GetFiles(dataDir)
                    .Select(p => new FileInfo(p))
                    .Where(f => (f.Name.EndsWith(".sql.enc", StringComparison.OrdinalIgnoreCase) ||
                                 f.Name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)) &&
                                f.Length > 0)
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
