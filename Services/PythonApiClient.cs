using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace PrintTrack.Services
{
    public interface IPythonApiClient
    {
        Task<string> CallForecastAsync(object data);
        Task<string> BackupDatabaseAsync();
        Task<string> VerifyRestoreAsync(string sqlFilePath, string? testDbName = null);
    }

    public class PythonApiClient : IPythonApiClient
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;
        private readonly ILogger<PythonApiClient> _logger;
        private string _cachedToken;
        private DateTime _tokenExpiry;

        private readonly string _pythonApiUrl;
        private readonly string _apiKey;

        public PythonApiClient(HttpClient httpClient, IConfiguration configuration, ILogger<PythonApiClient> logger)
        {
            _httpClient = httpClient;
            _configuration = configuration;
            _logger = logger;

            _pythonApiUrl = (configuration["ForecastApi:BaseUrl"] ?? "http://127.0.0.1:5000/")
                .TrimEnd('/') + "/";
            _apiKey = configuration["ForecastApi:ApiKey"] ?? string.Empty;
        }

        private async Task<string> GetTokenAsync()
        {
            // Return cached token if still valid
            if (!string.IsNullOrEmpty(_cachedToken) && DateTime.UtcNow < _tokenExpiry.AddMinutes(-5))
            {
                return _cachedToken;
            }

            try
            {
                if (string.IsNullOrWhiteSpace(_apiKey))
                {
                    throw new InvalidOperationException(
                        "ForecastApi:ApiKey is missing. Set it to the PYTHON_API_KEY value from PythonAPI/.env."
                    );
                }

                var requestBody = new { api_key = _apiKey };
                var payloadJson = JsonSerializer.Serialize(requestBody);

                HttpResponseMessage? response = null;
                const int maxAttempts = 3;
                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    try
                    {
                        using var content = new StringContent(payloadJson, Encoding.UTF8, "application/json");
                        response = await _httpClient.PostAsync($"{_pythonApiUrl}auth/token", content);
                        break;
                    }
                    catch (HttpRequestException) when (attempt < maxAttempts)
                    {
                        _logger.LogWarning(
                            "Python API not reachable yet on attempt {Attempt}/{MaxAttempts}. Retrying...",
                            attempt,
                            maxAttempts
                        );
                        await Task.Delay(TimeSpan.FromSeconds(1.5));
                    }
                }

                if (response == null)
                {
                    throw new HttpRequestException($"Unable to reach Python API at {_pythonApiUrl}auth/token");
                }

                var jsonResponse = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError(
                        "Python API token endpoint returned {StatusCode}: {Response}",
                        (int)response.StatusCode,
                        jsonResponse
                    );
                    throw new HttpRequestException(
                        $"Token endpoint returned {(int)response.StatusCode}: {jsonResponse}",
                        null,
                        response.StatusCode
                    );
                }

                using var jsonDocument = JsonDocument.Parse(jsonResponse);

                _cachedToken = jsonDocument.RootElement
                    .GetProperty("token")
                    .GetString();

                var expiresIn = jsonDocument.RootElement
                    .GetProperty("expires_in")
                    .GetInt32();

                _tokenExpiry = DateTime.UtcNow.AddSeconds(expiresIn);

                _logger.LogInformation("Successfully obtained JWT token from Python API");
                return _cachedToken;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to generate token from Python API");
                throw new Exception("Failed to authenticate with Python API", ex);
            }
        }

        public async Task<string> CallForecastAsync(object data)
        {
            try
            {
                var token = await GetTokenAsync();

                var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"{_pythonApiUrl}forecast"
                )
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(data),
                        Encoding.UTF8,
                        "application/json"
                    )
                };

                request.Headers.Add("Authorization", $"Bearer {token}");

                var response = await _httpClient.SendAsync(request);
                var result = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Forecast API call failed with status code {StatusCode}: {Response}", (int)response.StatusCode, result);
                    throw new Exception($"Forecast API call failed with status code {(int)response.StatusCode}: {result}");
                }
                _logger.LogInformation("Forecast API call successful");
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Forecast API call failed");
                throw new Exception("Failed to call forecast API", ex);
            }
        }

        public async Task<string> BackupDatabaseAsync()
        {
            try
            {
                var token = await GetTokenAsync();

                var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"{_pythonApiUrl}backup-database"
                );

                request.Headers.Add("Authorization", $"Bearer {token}");

                var response = await _httpClient.SendAsync(request);
                var result = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Database backup API call failed with status {StatusCode}", (int)response.StatusCode);
                }
                else
                {
                    _logger.LogInformation("Database backup API call successful");
                }
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Database backup API call failed");
                throw new Exception("Failed to call backup API", ex);
            }
        }

        public async Task<string> VerifyRestoreAsync(string sqlFilePath, string? testDbName = null)
        {
            try
            {
                var token = await GetTokenAsync();
                var payload = new
                {
                    sql_file_path = sqlFilePath,
                    test_db_name = testDbName
                };

                var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"{_pythonApiUrl}restore-verify"
                )
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(payload),
                        Encoding.UTF8,
                        "application/json"
                    )
                };

                request.Headers.Add("Authorization", $"Bearer {token}");

                var response = await _httpClient.SendAsync(request);
                var result = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Restore verification API call failed with status {StatusCode}", (int)response.StatusCode);
                }
                else
                {
                    _logger.LogInformation("Restore verification API call successful");
                }
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Restore verification API call failed");
                throw new Exception("Failed to call restore verification API", ex);
            }
        }
    }
}