using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class StockMovement
    {
        [Key]
        public int StockMovementID { get; set; }

        [ForeignKey(nameof(Item))]
        public int? ItemID { get; set; }

        [Required]
        [StringLength(100)]
        public string ItemName { get; set; } = string.Empty;

        [ForeignKey(nameof(User))]
        public int? UserId { get; set; }

        [ForeignKey(nameof(Sale))]
        public int? SaleID { get; set; }

        [Required]
        [StringLength(30)]
        public string ChangeType { get; set; } = string.Empty;

        public int PreviousQuantity { get; set; }

        public int NewQuantity { get; set; }

        public int QuantityChange { get; set; }

        [Required]
        [StringLength(255)]
        public string Reason { get; set; } = string.Empty;

        [Required]
        public DateTime CreatedAt { get; set; }

        public Inventory? Item { get; set; }

        public User? User { get; set; }

        public Sales? Sale { get; set; }
    }
}
