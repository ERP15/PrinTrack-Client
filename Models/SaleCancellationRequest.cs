using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class SaleCancellationRequest
    {
        [Key]
        public int SaleCancellationRequestID { get; set; }

        [ForeignKey(nameof(Sale))]
        public int SaleID { get; set; }

        [ForeignKey(nameof(RequestedByUser))]
        public int RequestedByUserId { get; set; }

        [Required]
        [StringLength(255)]
        public string Reason { get; set; } = string.Empty;

        [Required]
        [StringLength(20)]
        public string Status { get; set; } = "Pending"; // Pending, Approved, Rejected

        public DateTime RequestedAt { get; set; }

        [ForeignKey(nameof(ReviewedByUser))]
        public int? ReviewedByUserId { get; set; }

        public DateTime? ReviewedAt { get; set; }

        [StringLength(255)]
        public string? ReviewNotes { get; set; }

        public Sales? Sale { get; set; }

        public User? RequestedByUser { get; set; }

        public User? ReviewedByUser { get; set; }
    }
}
