namespace PrintTrack.Services
{
    public sealed class ScheduledBackupService : BackgroundService
    {
        private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(45);
        private static readonly TimeSpan PollInterval = TimeSpan.FromHours(1);
        private static readonly TimeSpan FailedAttemptRetryCooldown = TimeSpan.FromHours(6);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<ScheduledBackupService> _logger;

        public ScheduledBackupService(
            IServiceScopeFactory scopeFactory,
            IConfiguration configuration,
            IWebHostEnvironment environment,
            ILogger<ScheduledBackupService> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _environment = environment;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(StartupDelay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await EvaluateAndRunIfDueAsync(stoppingToken);

            using var timer = new PeriodicTimer(PollInterval);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (!await timer.WaitForNextTickAsync(stoppingToken))
                    {
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                await EvaluateAndRunIfDueAsync(stoppingToken);
            }
        }

        private async Task EvaluateAndRunIfDueAsync(CancellationToken stoppingToken)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var backupService = scope.ServiceProvider.GetRequiredService<IDatabaseBackupService>();
                var status = backupService.GetStatus();
                var nowUtc = DateTime.UtcNow;

                if (nowUtc < status.NextScheduledBackupUtc)
                {
                    return;
                }

                // Avoid repeated failure alerts every hour if a configuration or infrastructure issue persists
                if (status.LastAttemptUtc.HasValue &&
                    string.Equals(status.LastStatus, "Failed", StringComparison.OrdinalIgnoreCase) &&
                    nowUtc - status.LastAttemptUtc.Value < FailedAttemptRetryCooldown)
                {
                    return;
                }

                _logger.LogInformation(
                    "15-day scheduled database backup is due (interval={IntervalDays}d, lastSuccess={LastSuccessUtc}). Starting backup...",
                    status.IntervalDays,
                    status.LastSuccessfulBackupUtc?.ToString("O") ?? "never");

                var backupResult = await backupService.BackupDatabaseAsync("Scheduled", stoppingToken);
                if (!backupResult.Success)
                {
                    _logger.LogError("Scheduled database backup failed: {Error}", backupResult.Error);
                    return;
                }

                var settings = BackupConfigResolver.Resolve(_configuration, _environment.ContentRootPath);
                if (settings.RunRestoreVerificationAfterScheduledBackup && !string.IsNullOrWhiteSpace(backupResult.BlobName))
                {
                    var restoreResult = await backupService.VerifyRestoreAsync(
                        backupResult.BlobName,
                        "Scheduled",
                        stoppingToken);

                    if (!restoreResult.Success)
                    {
                        _logger.LogError("Scheduled restore verification failed: {Error}", restoreResult.Error);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // App shutting down
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in scheduled backup service.");
            }
        }
    }
}
