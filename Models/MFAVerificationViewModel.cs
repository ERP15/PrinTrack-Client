namespace PrintTrack.Models
{
    public class MFAVerificationViewModel
    {
        public int UserId { get; set; }
        public string Username { get; set; } = null!;
        public string MaskEmail { get; set; } = null!; // For displaying masked email
        public string MFAType { get; set; } = "Email"; // Email or TOTP
        public string VerificationCode { get; set; } = string.Empty;
        public bool RememberDevice { get; set; } = false;
        public bool AllowRememberDevice { get; set; } = true;
        public int AttemptRemaining { get; set; } = 3;
    }
}
