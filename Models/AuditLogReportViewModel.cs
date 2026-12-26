namespace PrintTrack.Models
{
    public class AuditLogReportViewModel
    {
        public List<AuditLog> Logs { get; set; } = new();
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public DateTime GeneratedAt { get; set; }
    }
}
