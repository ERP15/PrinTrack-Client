using System.ComponentModel.DataAnnotations;

namespace PrintTrack.Models
{
    public class TrustedDevice
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }
        public User User { get; set; } = null!;

        [Required]
        [MaxLength(64)]
        public string TokenHash { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public DateTime? LastUsedAtUtc { get; set; }
        public DateTime? RevokedAtUtc { get; set; }

        [MaxLength(256)]
        public string? UserAgent { get; set; }

        [MaxLength(64)]
        public string? IpAddress { get; set; }
    }
}
