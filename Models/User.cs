using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class User
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }
        [Required]
        public string user_email { get; set; } = null!;
        [Required]
        public string username { get; set; } = null!;
        [Required]
        [StringLength(128, MinimumLength = 8,
            ErrorMessage = "Password must be between 8 and 128 characters.")]
        [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9]).+$",
            ErrorMessage = "Password must include uppercase, lowercase, a number, and a special character.")]
        public string password { get; set; } = null!;
        [Required]
        public string user_role { get; set; } = "user";

        public string? passwordResetToken { get; set; }

        public DateTime? passwordResetTokenExpiration { get; set; }

        public bool IsMFARequired { get; set; } = true;    
        public bool MustChangePassword { get; set; }

        /// <summary>
        /// False means the account is deactivated. Inactive accounts cannot log in
        /// and any existing session is terminated on the next request.
        /// </summary>
        public bool IsActive { get; set; } = true;

        /// <summary>
        /// Soft-delete flag. Deleted users are hidden from User Management and cannot log in,
        /// while all historical sales, credit, and audit records they processed remain intact.
        /// </summary>
        public bool IsDeleted { get; set; } = false;

        public DateTime? DeletedAt { get; set; }

        public MFASettings? MFASettings { get; set; }

    }
}
