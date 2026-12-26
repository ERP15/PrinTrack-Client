using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintTrack.Models
{
    [Table("activitylogs")]
    public class AuditLog
    {
        [Key]
        [Column("LogID")]
        public int LogId { get; set; }

        [Column("Id")]
        public int? UserId { get; set; }

        [Column("Username")]
        [StringLength(100)]
        public string? Username { get; set; }

        [Column("Action")]
        [StringLength(255)]
        public string? Action { get; set; }

        [Column("EntityType")]
        [StringLength(60)]
        public string? EntityType { get; set; }

        [Column("EntityId")]
        [StringLength(64)]
        public string? EntityId { get; set; }

        [Column("Reason")]
        [StringLength(255)]
        public string? Reason { get; set; }

        [Column("BeforeValues")]
        public string? BeforeValues { get; set; }

        [Column("AfterValues")]
        public string? AfterValues { get; set; }

        [Column("DateTime")]
        public DateTime DateTime { get; set; }

        public User? User { get; set; }
    }
}
