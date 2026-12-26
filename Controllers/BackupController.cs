using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Data;
using PrintTrack.Services;

namespace PrintTrack.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class BackupController : ControllerBase
    {
        private readonly IDatabaseBackupService _backupService;
        private readonly ApplicationDBContext _context;
        private readonly ILogger<BackupController> _logger;

        public BackupController(
            IDatabaseBackupService backupService,
            ApplicationDBContext context,
            ILogger<BackupController> logger)
        {
            _backupService = backupService;
            _context = context;
            _logger = logger;
        }

        [HttpPost("trigger")]
        [Authorize(Roles = "Admin,Owner")]
        public async Task<IActionResult> TriggerBackup(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Database backup triggered");
            var result = await _backupService.BackupDatabaseAsync("Manual", cancellationToken);

            if (result.Success)
            {
                _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                    actor: User,
                    action: $"Manual database backup completed successfully via API. File: {result.File}",
                    entityType: "Backup",
                    entityId: result.File,
                    afterValues: new
                    {
                        result.File,
                        result.BlobName,
                        result.Sha256,
                        result.Verified,
                        result.DeletedExpiredRemote,
                        result.DeletedExpiredLocal
                    }));
                await _context.SaveChangesAsync(cancellationToken);
            }

            return result.Success ? Ok(result) : StatusCode(StatusCodes.Status500InternalServerError, result);
        }

        [HttpPost("verify-restore")]
        [Authorize(Roles = "Admin,Owner")]
        public async Task<IActionResult> VerifyRestore([FromBody] VerifyRestoreRequest? request, CancellationToken cancellationToken)
        {
            _logger.LogInformation("Restore verification triggered against isolated test database");
            var result = await _backupService.VerifyRestoreAsync(request?.BlobName, "Manual", cancellationToken);

            return result.Success ? Ok(result) : StatusCode(StatusCodes.Status500InternalServerError, result);
        }

        [HttpGet("status")]
        [Authorize(Roles = "Admin,Owner")]
        public IActionResult GetStatus()
        {
            return Ok(_backupService.GetStatus());
        }
    }

    public sealed class VerifyRestoreRequest
    {
        public string? BlobName { get; set; }
    }
}
