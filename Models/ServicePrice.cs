using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    public class ServicePrice
    {
        [Key]
        public int ServicePriceID { get; set; }

        [Required]
        [StringLength(50)]
        public string ServiceType { get; set; } = string.Empty;

        [Required]
        [StringLength(50)]
        public string OptionKey { get; set; } = string.Empty;

        [Required]
        [Range(0.01, 999999.99)]
        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitPrice { get; set; }

        public bool IsActive { get; set; } = true;
    }
}
