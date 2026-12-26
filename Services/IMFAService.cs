using PrintTrack.Models;

namespace PrintTrack.Services
{
    public interface IMFAService
    {
        Task<string> GenerateAndSendMFACodeAsync(int userId, string email);

        Task<bool> VerifyMFACodeAsync (int userId, string code);

        string GenerateTOTPSecret(int userId);

        bool VerifyTOTPCode(string secret, string code);
        List<string> GenerateBackupCodes();

        Task<bool> VerifyAndConsumeBackupCodeAsync(int userId, string code);

        Task<bool> IsMFAEnabledAsync(int userId);

        Task<MFASettings?> GetMFASettingsAsync(int userId);

    }
}
