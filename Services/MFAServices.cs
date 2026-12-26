using System.Security.Cryptography;
using System.Text;
using PrintTrack.Data; 
using PrintTrack.Models;
using Microsoft.EntityFrameworkCore;
using OtpNet;
namespace PrintTrack.Services
{
    public class MFAServices : IMFAService
    {
        private readonly ApplicationDBContext _context;
        private readonly IEmailServices _emailService;
        private readonly ILogger<MFAServices> _logger;

        public MFAServices(ApplicationDBContext context, IEmailServices emailService, ILogger<MFAServices> logger)
        {
            _context = context;
            _emailService = emailService;
            _logger = logger;
        }

        public async Task<string> GenerateAndSendMFACodeAsync(int userId, string email)
        {
            try
            {
                var code = GenerateRandomCode(6);
                var mfaAttempt = new MFAVerificationAttempt
                {
                    UserId = userId,
                    VerificationCode = code,
                    MFAType = "Email",
                    CreatedAt = DateTime.UtcNow,
                    ExpiresAt = DateTime.UtcNow.AddMinutes(10),
                    IsVerified = false,
                    AttemptCount = 0 // Code valid for 10 minutes
                };

                _context.MFAVerificationAttempts.Add(mfaAttempt);

                await _context.SaveChangesAsync();

                var subject = "PrintTrack MFA Code";
                var body = $@"
                    <p>Your MFA verification code is:</p>
                    <h2 style='color: #007bff; font-weight: bold;'>{code}</h2>
                    <p>This code will expire in 10 minutes.</p>
                    <p>If you did not request this code, please ignore this email.</p>
                ";

                await _emailService.SendEmailAsync(email, subject, body);

                return code;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating and sending MFA code for user {UserId}", userId);
                throw;
            }
        }

        public async Task<bool> VerifyMFACodeAsync(int userId, string code)
        {
            try
            {
               var attempt = await _context.MFAVerificationAttempts
                     .Where(x => x.UserId == userId && x.MFAType == "Email" && !x.IsVerified)
                    .OrderByDescending(x => x.CreatedAt)
                    .FirstOrDefaultAsync();

                if (attempt == null)
                    return false;

                if (DateTime.UtcNow > attempt.ExpiresAt)
                    return false;

                if (attempt.AttemptCount >= 3)
                    return false;

                attempt.AttemptCount++;

                if (attempt.VerificationCode == code)
                {
                    attempt.IsVerified = true;
                    await _context.SaveChangesAsync();
                    return true;
                }
                else
                {
                    await _context.SaveChangesAsync();
                    return false;
                }


            }
            catch (Exception ex)
            {
                _logger.LogError($"Error verifying MFA code: {ex.Message}");
                throw;
            }
        }

        public string GenerateTOTPSecret(int userId)
        {
            var key = KeyGeneration.GenerateRandomKey(32);
            var base32String = Base32Encoding.ToString(key);
            return base32String;
        }

        public bool VerifyTOTPCode(string secret, string code)
        {
            try
            {
                var totp = new Totp(Base32Encoding.ToBytes(secret));
                return totp.VerifyTotp(code, out long timeStepMatched, VerificationWindow.RfcSpecifiedNetworkDelay);
            }
            catch
            {
                return false;
            }
        }

        public List<string> GenerateBackupCodes()
        {
            var backupCodes = new List<string>();
            for (int i = 0; i < 10; i++)
            {
                backupCodes.Add(GenerateRandomCode(8));
            }
            return backupCodes;
        }

        public async Task<bool> VerifyAndConsumeBackupCodeAsync(int userId, string code)
        {
            try
            {
                var mfaSettings = await _context.MFASettings.FirstOrDefaultAsync(x => x.UserId == userId);

                if (mfaSettings == null || string.IsNullOrEmpty(mfaSettings.BackupCodes))
                    return false;

                var backupCodes = mfaSettings.BackupCodes.Split(',').ToList();

                if (backupCodes.Contains(code))
                {
                    var newBackupCodes = backupCodes.Where(x => x != code).ToList();
                    mfaSettings.BackupCodes = string.Join(",", newBackupCodes);
                    mfaSettings.UpdatedAt = DateTime.UtcNow.ToString("o");
                    await _context.SaveChangesAsync();
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error verifying and consuming backup code for user {UserId}", userId);
                throw;
            }
        }

        public async Task<bool> IsMFAEnabledAsync(int userId)
        {
            var user = await _context.Users.FirstOrDefaultAsync(x => x.Id == userId);
            return user?.IsMFARequired ?? false;
        }

        public async Task<MFASettings?> GetMFASettingsAsync(int userId)
        {
            return await _context.MFASettings.FirstOrDefaultAsync(x => x.UserId == userId);
        }

        private string GenerateRandomCode(int length)
        {
            const string chars = "0123456789";
            var random = new Random();
            return new string(Enumerable.Range(0, length)
                .Select(_ => chars[random.Next(chars.Length)])
                .ToArray());

        }
    }
}
