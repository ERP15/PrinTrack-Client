using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class CreditAdjustment
    {
        [Key]
        public int CreditAdjustmentID { get; set; }

        [ForeignKey(nameof(Sale))]
        public int SaleID { get; set; }

        [Required]
        [StringLength(100)]
        public string ClientName { get; set; } = string.Empty;

        [Required]
        [StringLength(30)]
        public string AdjustmentType { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal AdjustmentAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal PreviousBalance { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal NewBalance { get; set; }

        [Required]
        [StringLength(255)]
        public string Reason { get; set; } = string.Empty;

        [ForeignKey(nameof(ApprovedByUser))]
        public int ApprovedByUserId { get; set; }

        public DateTime CreatedAt { get; set; }

        public Sales? Sale { get; set; }

        public User? ApprovedByUser { get; set; }
    }
}
