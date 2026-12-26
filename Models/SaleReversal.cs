using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class SaleReversal
    {
        [Key]
        public int SaleReversalID { get; set; }

        [ForeignKey(nameof(OriginalSale))]
        public int OriginalSaleID { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ReversedAmount { get; set; }

        [Required]
        [StringLength(255)]
        public string Reason { get; set; } = string.Empty;

        [ForeignKey(nameof(ApprovedByUser))]
        public int ApprovedByUserId { get; set; }

        public DateTime ReversedAt { get; set; }

        public Sales? OriginalSale { get; set; }

        public User? ApprovedByUser { get; set; }
    }
}
