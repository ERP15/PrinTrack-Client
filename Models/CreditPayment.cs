using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class CreditPayment
    {
        [Key]
        public int CreditPaymentID { get; set; }

        [ForeignKey(nameof(Sale))]
        public int SaleID { get; set; }

        [Required]
        [StringLength(100)]
        public string ClientName { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [Required]
        [StringLength(50)]
        public string PaymentMethod { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal PreviousBalance { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal RemainingBalance { get; set; }

        [ForeignKey(nameof(RecordedByUser))]
        public int RecordedByUserId { get; set; }

        public DateTime PaymentDate { get; set; }

        [StringLength(255)]
        public string? Notes { get; set; }

        public Sales? Sale { get; set; }

        public User? RecordedByUser { get; set; }
    }
}
