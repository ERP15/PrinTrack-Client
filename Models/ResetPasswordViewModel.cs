using System.ComponentModel.DataAnnotations;
namespace PrintTrack.Models
{
    public class ResetPasswordViewModel
    {
        [Required]
        [EmailAddress]
        public string user_email { get; set; } = null!;
        [Required]
        public string token { get; set; } = null!;

        [Required]
        [StringLength(128, MinimumLength = 8,
            ErrorMessage = "Password must be between 8 and 128 characters.")]
        [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9]).+$",
            ErrorMessage = "Password must include uppercase, lowercase, a number, and a special character.")]
        [DataType(DataType.Password)]
        public string password { get; set; } = null!;

        [Required]
        [Compare("password", ErrorMessage = "Passwords do not match.")]
        [DataType(DataType.Password)]
        public string confirmPassword { get; set; } = null!;
    }
}
