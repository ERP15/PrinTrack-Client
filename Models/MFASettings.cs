using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class MFASettings
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        [Required]
        public int UserId { get; set; }

        public User User { get; set; } = null!;

        public bool IsEmailMFAEnabled { get; set; } = true;

        public bool IsTOTPEnabled { get; set; } = false;

        public string? TOTPSecretKey { get; set; }

        public bool IsSMSMFAEnabled { get; set; } = false;

        public string? BackupCodes { get; set; }

        public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("o");

        public string UpdatedAt { get; set; } = DateTime.UtcNow.ToString("o");
    }
}