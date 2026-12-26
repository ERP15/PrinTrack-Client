using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace PrintTrack.Services
{
    public sealed class BackupSettings
    {
        public int IntervalDays { get; set; } = 15;
        public int RetentionDays { get; set; } = 90;
        public int MinRetainedBackups { get; set; } = 3;
        public string BlobPrefix { get; set; } = "database-backups/";
        public bool RunRestoreVerificationAfterScheduledBackup { get; set; } = true;
        public string? RestoreTestDatabase { get; set; }
        public string? AlertEmail { get; set; }
        public string? EncryptionKey { get; set; }
        public string? AzureStorageConnectionString { get; set; }
        public string? AzureStorageContainer { get; set; }
    }

    public sealed class AzureBackupBlobInfo
    {
        public string Name { get; set; } = string.Empty;
        public DateTimeOffset LastModifiedUtc { get; set; }
        public long ContentLength { get; set; }
    }

    public sealed class DownloadedBackupBlob
    {
        public byte[] Data { get; set; } = Array.Empty<byte>();
        public string ActualSha256 { get; set; } = string.Empty;
        public string? MetadataSha256 { get; set; }
        public string? MetadataPlaintextSha256 { get; set; }
    }

    public static class BackupConfigResolver
    {
        public const string RequiredBlobPrefix = "database-backups/";

        public static BackupSettings Resolve(IConfiguration configuration, string contentRootPath)
        {
            var dotEnv = LoadDotEnvValues(Path.Combine(contentRootPath, "PythonAPI", ".env"));

            string? GetSetting(string envKey, string configKey)
            {
                var fromEnv = Environment.GetEnvironmentVariable(envKey);
                if (!string.IsNullOrWhiteSpace(fromEnv))
                {
                    return Unquote(fromEnv);
                }

                var fromConfig = configuration[configKey];
                if (!string.IsNullOrWhiteSpace(fromConfig))
                {
                    return Unquote(fromConfig);
                }

                if (dotEnv.TryGetValue(envKey, out var fromDotEnv) && !string.IsNullOrWhiteSpace(fromDotEnv))
                {
                    return fromDotEnv;
                }

                return null;
            }

            int GetIntSetting(string envKey, string configKey, int defaultValue, int minValue)
            {
                var raw = GetSetting(envKey, configKey);
                return int.TryParse(raw, out var parsed) && parsed >= minValue ? parsed : defaultValue;
            }

            bool GetBoolSetting(string envKey, string configKey, bool defaultValue)
            {
                var raw = GetSetting(envKey, configKey);
                return bool.TryParse(raw, out var parsed) ? parsed : defaultValue;
            }

            return new BackupSettings
            {
                IntervalDays = GetIntSetting("BACKUP_INTERVAL_DAYS", "BackupSettings:IntervalDays", 15, 1),
                RetentionDays = GetIntSetting("BACKUP_RETENTION_DAYS", "BackupSettings:RetentionDays", 90, 1),
                MinRetainedBackups = GetIntSetting("BACKUP_MIN_RETAINED_BACKUPS", "BackupSettings:MinRetainedBackups", 3, 1),
                BlobPrefix = RequiredBlobPrefix,
                RunRestoreVerificationAfterScheduledBackup = GetBoolSetting(
                    "BACKUP_RUN_RESTORE_TEST_AFTER_SCHEDULED",
                    "BackupSettings:RunRestoreVerificationAfterScheduledBackup",
                    true),
                RestoreTestDatabase = GetSetting("BACKUP_RESTORE_TEST_DB", "BackupSettings:RestoreTestDatabase"),
                AlertEmail = GetSetting("BACKUP_ALERT_EMAIL", "BackupSettings:AlertEmail"),
                EncryptionKey = GetSetting("BACKUP_ENCRYPTION_KEY", "BackupSettings:EncryptionKey"),
                AzureStorageConnectionString = GetSetting("AZURE_STORAGE_CONNECTION_STRING", "BackupSettings:AzureStorageConnectionString"),
                AzureStorageContainer = GetSetting("AZURE_STORAGE_CONTAINER", "BackupSettings:AzureStorageContainer")
            };
        }

        public static bool TryDecodeEncryptionKey(string? base64Key, out byte[] key, out string error)
        {
            key = Array.Empty<byte>();
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(base64Key))
            {
                error = "Backup encryption key is not configured. Set a 32-byte Base64 key in environment variable BACKUP_ENCRYPTION_KEY (or BackupSettings:EncryptionKey in protected configuration).";
                return false;
            }

            try
            {
                var decoded = Convert.FromBase64String(base64Key.Trim());
                if (decoded.Length != 32)
                {
                    error = "Backup encryption key must decode to exactly 32 bytes (256-bit AES-GCM key).";
                    return false;
                }

                key = decoded;
                return true;
            }
            catch (FormatException)
            {
                error = "Backup encryption key is not valid Base64.";
                return false;
            }
        }

        private static Dictionary<string, string> LoadDotEnvValues(string envFilePath)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(envFilePath))
            {
                return values;
            }

            try
            {
                foreach (var rawLine in File.ReadLines(envFilePath))
                {
                    var line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                    {
                        continue;
                    }

                    var separatorIndex = line.IndexOf('=');
                    if (separatorIndex <= 0)
                    {
                        continue;
                    }

                    var key = line.Substring(0, separatorIndex).Trim();
                    var val = Unquote(line.Substring(separatorIndex + 1));
                    if (!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(val))
                    {
                        values[key] = val;
                    }
                }
            }
            catch
            {
                // Ignore unreadable .env file; callers validate required settings explicitly
            }

            return values;
        }

        private static string Unquote(string value)
        {
            var trimmed = value.Trim();
            if (trimmed.Length >= 2 &&
                ((trimmed.StartsWith('"') && trimmed.EndsWith('"')) ||
                 (trimmed.StartsWith('\'') && trimmed.EndsWith('\''))))
            {
                return trimmed.Substring(1, trimmed.Length - 2).Trim();
            }

            return trimmed;
        }
    }

    public static class BackupEncryptionHelper
    {
        private static readonly byte[] MagicHeader = { 0x50, 0x54, 0x42, 0x4B }; // "PTBK"
        private const byte FormatVersion = 0x01;
        private const int NonceSize = 12;
        private const int TagSize = 16;
        private const int HeaderSize = 4 + 1 + NonceSize; // magic + version + nonce

        public static byte[] Encrypt(byte[] plaintext, byte[] key)
        {
            if (key.Length != 32)
            {
                throw new ArgumentException("AES-256-GCM requires a 32-byte key.", nameof(key));
            }

            var nonce = new byte[NonceSize];
            RandomNumberGenerator.Fill(nonce);

            var associatedData = new byte[HeaderSize];
            Buffer.BlockCopy(MagicHeader, 0, associatedData, 0, MagicHeader.Length);
            associatedData[4] = FormatVersion;
            Buffer.BlockCopy(nonce, 0, associatedData, 5, NonceSize);

            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[TagSize];

            using var aesGcm = new AesGcm(key, TagSize);
            aesGcm.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);

            var output = new byte[HeaderSize + TagSize + ciphertext.Length];
            Buffer.BlockCopy(associatedData, 0, output, 0, HeaderSize);
            Buffer.BlockCopy(tag, 0, output, HeaderSize, TagSize);
            Buffer.BlockCopy(ciphertext, 0, output, HeaderSize + TagSize, ciphertext.Length);
            return output;
        }

        public static byte[] Decrypt(byte[] encryptedData, byte[] key)
        {
            if (key.Length != 32)
            {
                throw new ArgumentException("AES-256-GCM requires a 32-byte key.", nameof(key));
            }

            if (encryptedData.Length < HeaderSize + TagSize)
            {
                throw new CryptographicException("Encrypted backup payload is truncated or invalid.");
            }

            for (var i = 0; i < MagicHeader.Length; i++)
            {
                if (encryptedData[i] != MagicHeader[i])
                {
                    throw new CryptographicException("Invalid encrypted backup header.");
                }
            }

            if (encryptedData[4] != FormatVersion)
            {
                throw new CryptographicException($"Unsupported encrypted backup version: {encryptedData[4]}.");
            }

            var associatedData = new byte[HeaderSize];
            Buffer.BlockCopy(encryptedData, 0, associatedData, 0, HeaderSize);

            var nonce = new byte[NonceSize];
            Buffer.BlockCopy(encryptedData, 5, nonce, 0, NonceSize);

            var tag = new byte[TagSize];
            Buffer.BlockCopy(encryptedData, HeaderSize, tag, 0, TagSize);

            var cipherLength = encryptedData.Length - HeaderSize - TagSize;
            var ciphertext = new byte[cipherLength];
            Buffer.BlockCopy(encryptedData, HeaderSize + TagSize, ciphertext, 0, cipherLength);

            var plaintext = new byte[cipherLength];
            using var aesGcm = new AesGcm(key, TagSize);
            aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);
            return plaintext;
        }

        public static string ComputeSha256Hex(byte[] data)
        {
            var hash = SHA256.HashData(data);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public static byte[] ComputeMd5Bytes(byte[] data)
        {
            return MD5.HashData(data);
        }
    }

    public sealed class AzureBlobBackupClient
    {
        private const string StorageApiVersion = "2021-08-06";
        private readonly HttpClient _httpClient;

        public AzureBlobBackupClient(HttpClient httpClient)
        {
            _httpClient = httpClient;
            _httpClient.Timeout = TimeSpan.FromMinutes(5);
        }

        public async Task UploadEncryptedBackupAsync(
            string connectionString,
            string containerName,
            string blobName,
            byte[] encryptedData,
            string encryptedSha256,
            string plaintextSha256,
            DateTime utcTimestamp,
            CancellationToken cancellationToken = default)
        {
            var account = ParseConnectionString(connectionString);
            var normalizedContainer = containerName.Trim().Trim('/');
            var normalizedBlob = NormalizeBlobName(blobName);

            var url = $"{account.BaseUri}/{Uri.EscapeDataString(normalizedContainer)}/{EscapeBlobPath(normalizedBlob)}";
            using var request = new HttpRequestMessage(HttpMethod.Put, url);

            var md5Bytes = BackupEncryptionHelper.ComputeMd5Bytes(encryptedData);
            var md5Base64 = Convert.ToBase64String(md5Bytes);

            var content = new ByteArrayContent(encryptedData);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            content.Headers.ContentMD5 = md5Bytes;
            request.Content = content;

            var xMsHeaders = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["x-ms-blob-type"] = "BlockBlob",
                ["x-ms-date"] = DateTime.UtcNow.ToString("R", CultureInfo.InvariantCulture),
                ["x-ms-meta-createdutc"] = utcTimestamp.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture),
                ["x-ms-meta-encryption"] = "AES-256-GCM",
                ["x-ms-meta-plaintextsha256"] = plaintextSha256,
                ["x-ms-meta-sha256"] = encryptedSha256,
                ["x-ms-version"] = StorageApiVersion
            };

            foreach (var header in xMsHeaders)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            var canonicalResource = $"/{account.AccountName}/{normalizedContainer}/{normalizedBlob}";
            SignSharedKey(
                request,
                account,
                "PUT",
                encryptedData.Length.ToString(CultureInfo.InvariantCulture),
                md5Base64,
                "application/octet-stream",
                xMsHeaders,
                canonicalResource);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorCode = response.Headers.TryGetValues("x-ms-error-code", out var vals)
                    ? vals.FirstOrDefault()
                    : response.ReasonPhrase;
                throw new InvalidOperationException(
                    $"Azure Blob Storage upload failed with HTTP {(int)response.StatusCode} ({errorCode}).");
            }
        }

        public async Task<DownloadedBackupBlob> DownloadBlobAsync(
            string connectionString,
            string containerName,
            string blobName,
            CancellationToken cancellationToken = default)
        {
            var account = ParseConnectionString(connectionString);
            var normalizedContainer = containerName.Trim().Trim('/');
            var normalizedBlob = NormalizeBlobName(blobName);

            var url = $"{account.BaseUri}/{Uri.EscapeDataString(normalizedContainer)}/{EscapeBlobPath(normalizedBlob)}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);

            var xMsHeaders = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["x-ms-date"] = DateTime.UtcNow.ToString("R", CultureInfo.InvariantCulture),
                ["x-ms-version"] = StorageApiVersion
            };

            foreach (var header in xMsHeaders)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            var canonicalResource = $"/{account.AccountName}/{normalizedContainer}/{normalizedBlob}";
            SignSharedKey(request, account, "GET", string.Empty, string.Empty, string.Empty, xMsHeaders, canonicalResource);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorCode = response.Headers.TryGetValues("x-ms-error-code", out var vals)
                    ? vals.FirstOrDefault()
                    : response.ReasonPhrase;
                throw new InvalidOperationException(
                    $"Azure Blob Storage download failed with HTTP {(int)response.StatusCode} ({errorCode}).");
            }

            var data = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var actualSha256 = BackupEncryptionHelper.ComputeSha256Hex(data);

            string? GetMeta(string key) =>
                response.Headers.TryGetValues(key, out var headerValues)
                    ? headerValues.FirstOrDefault()?.Trim()
                    : null;

            return new DownloadedBackupBlob
            {
                Data = data,
                ActualSha256 = actualSha256,
                MetadataSha256 = GetMeta("x-ms-meta-sha256"),
                MetadataPlaintextSha256 = GetMeta("x-ms-meta-plaintextsha256")
            };
        }

        public async Task<List<AzureBackupBlobInfo>> ListBackupBlobsAsync(
            string connectionString,
            string containerName,
            string prefix = BackupConfigResolver.RequiredBlobPrefix,
            CancellationToken cancellationToken = default)
        {
            var account = ParseConnectionString(connectionString);
            var normalizedContainer = containerName.Trim().Trim('/');
            var results = new List<AzureBackupBlobInfo>();
            string? marker = null;

            do
            {
                var queryParams = new SortedDictionary<string, string>(StringComparer.Ordinal)
                {
                    ["comp"] = "list",
                    ["prefix"] = prefix,
                    ["restype"] = "container"
                };

                if (!string.IsNullOrEmpty(marker))
                {
                    queryParams["marker"] = marker;
                }

                var queryString = string.Join("&", queryParams.Select(kvp =>
                    $"{Uri.EscapeDataString(kvp.Key)}={Uri.EscapeDataString(kvp.Value)}"));
                var url = $"{account.BaseUri}/{Uri.EscapeDataString(normalizedContainer)}?{queryString}";

                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                var xMsHeaders = new SortedDictionary<string, string>(StringComparer.Ordinal)
                {
                    ["x-ms-date"] = DateTime.UtcNow.ToString("R", CultureInfo.InvariantCulture),
                    ["x-ms-version"] = StorageApiVersion
                };

                foreach (var header in xMsHeaders)
                {
                    request.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }

                var canonicalResourceBuilder = new StringBuilder($"/{account.AccountName}/{normalizedContainer}");
                foreach (var kvp in queryParams)
                {
                    canonicalResourceBuilder.Append('\n').Append(kvp.Key).Append(':').Append(kvp.Value);
                }

                SignSharedKey(
                    request,
                    account,
                    "GET",
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    xMsHeaders,
                    canonicalResourceBuilder.ToString());

                using var response = await _httpClient.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    var errorCode = response.Headers.TryGetValues("x-ms-error-code", out var vals)
                        ? vals.FirstOrDefault()
                        : response.ReasonPhrase;
                    throw new InvalidOperationException(
                        $"Azure Blob Storage list failed with HTTP {(int)response.StatusCode} ({errorCode}).");
                }

                var xmlContent = await response.Content.ReadAsStringAsync(cancellationToken);
                var doc = XDocument.Parse(xmlContent);
                var blobsElement = doc.Root?.Element("Blobs");
                if (blobsElement != null)
                {
                    foreach (var blobElement in blobsElement.Elements("Blob"))
                    {
                        var name = blobElement.Element("Name")?.Value;
                        var props = blobElement.Element("Properties");
                        var lastModifiedRaw = props?.Element("Last-Modified")?.Value;
                        var lengthRaw = props?.Element("Content-Length")?.Value;

                        if (string.IsNullOrWhiteSpace(name))
                        {
                            continue;
                        }

                        DateTimeOffset.TryParse(lastModifiedRaw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var lastModified);
                        long.TryParse(lengthRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var length);

                        results.Add(new AzureBackupBlobInfo
                        {
                            Name = name,
                            LastModifiedUtc = lastModified.ToUniversalTime(),
                            ContentLength = length
                        });
                    }
                }

                marker = doc.Root?.Element("NextMarker")?.Value;
            } while (!string.IsNullOrWhiteSpace(marker));

            return results;
        }

        public async Task DeleteBlobAsync(
            string connectionString,
            string containerName,
            string blobName,
            CancellationToken cancellationToken = default)
        {
            var account = ParseConnectionString(connectionString);
            var normalizedContainer = containerName.Trim().Trim('/');
            var normalizedBlob = NormalizeBlobName(blobName);

            var url = $"{account.BaseUri}/{Uri.EscapeDataString(normalizedContainer)}/{EscapeBlobPath(normalizedBlob)}";
            using var request = new HttpRequestMessage(HttpMethod.Delete, url);

            var xMsHeaders = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["x-ms-date"] = DateTime.UtcNow.ToString("R", CultureInfo.InvariantCulture),
                ["x-ms-version"] = StorageApiVersion
            };

            foreach (var header in xMsHeaders)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            var canonicalResource = $"/{account.AccountName}/{normalizedContainer}/{normalizedBlob}";
            SignSharedKey(request, account, "DELETE", string.Empty, string.Empty, string.Empty, xMsHeaders, canonicalResource);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
            {
                var errorCode = response.Headers.TryGetValues("x-ms-error-code", out var vals)
                    ? vals.FirstOrDefault()
                    : response.ReasonPhrase;
                throw new InvalidOperationException(
                    $"Azure Blob Storage delete failed with HTTP {(int)response.StatusCode} ({errorCode}).");
            }
        }

        private static string NormalizeBlobName(string blobName)
        {
            var normalized = blobName.Trim().TrimStart('/');
            if (!normalized.StartsWith(BackupConfigResolver.RequiredBlobPrefix, StringComparison.Ordinal))
            {
                normalized = BackupConfigResolver.RequiredBlobPrefix + normalized;
            }

            return normalized;
        }

        private static string EscapeBlobPath(string blobPath)
        {
            return string.Join("/", blobPath.Split('/').Select(Uri.EscapeDataString));
        }

        private static void SignSharedKey(
            HttpRequestMessage request,
            ParsedAzureAccount account,
            string verb,
            string contentLength,
            string contentMd5,
            string contentType,
            SortedDictionary<string, string> xMsHeaders,
            string canonicalizedResource)
        {
            var canonicalHeaders = new StringBuilder();
            foreach (var kvp in xMsHeaders)
            {
                canonicalHeaders.Append(kvp.Key.ToLowerInvariant())
                    .Append(':')
                    .Append(kvp.Value.Trim())
                    .Append('\n');
            }

            var stringToSign =
                $"{verb}\n" +
                "\n" + // Content-Encoding
                "\n" + // Content-Language
                $"{contentLength}\n" +
                $"{contentMd5}\n" +
                $"{contentType}\n" +
                "\n" + // Date (omitted when x-ms-date is set)
                "\n" + // If-Modified-Since
                "\n" + // If-Match
                "\n" + // If-None-Match
                "\n" + // If-Unmodified-Since
                "\n" + // Range
                $"{canonicalHeaders}" +
                $"{canonicalizedResource}";

            using var hmac = new HMACSHA256(account.AccountKeyBytes);
            var signature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(stringToSign)));
            request.Headers.Authorization = new AuthenticationHeaderValue("SharedKey", $"{account.AccountName}:{signature}");
        }

        private static ParsedAzureAccount ParseConnectionString(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Azure Storage connection string is not configured.");
            }

            var parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var segment in connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = segment.IndexOf('=');
                if (idx > 0)
                {
                    parts[segment.Substring(0, idx).Trim()] = segment.Substring(idx + 1).Trim();
                }
            }

            if (!parts.TryGetValue("AccountName", out var accountName) || string.IsNullOrWhiteSpace(accountName) ||
                !parts.TryGetValue("AccountKey", out var accountKey) || string.IsNullOrWhiteSpace(accountKey))
            {
                throw new InvalidOperationException("Azure Storage connection string is missing AccountName or AccountKey.");
            }

            byte[] accountKeyBytes;
            try
            {
                accountKeyBytes = Convert.FromBase64String(accountKey);
            }
            catch (FormatException)
            {
                throw new InvalidOperationException("Azure Storage AccountKey is not valid Base64.");
            }

            string baseUri;
            if (parts.TryGetValue("BlobEndpoint", out var blobEndpoint) && !string.IsNullOrWhiteSpace(blobEndpoint))
            {
                baseUri = blobEndpoint.TrimEnd('/');
            }
            else
            {
                var endpointSuffix = parts.TryGetValue("EndpointSuffix", out var suffix) && !string.IsNullOrWhiteSpace(suffix)
                    ? suffix
                    : "core.windows.net";
                // Enforce HTTPS for off-site backup transfers
                baseUri = $"https://{accountName}.blob.{endpointSuffix}";
            }

            return new ParsedAzureAccount(accountName, accountKeyBytes, baseUri);
        }

        private sealed record ParsedAzureAccount(string AccountName, byte[] AccountKeyBytes, string BaseUri);
    }
}
