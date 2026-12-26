using System.ComponentModel.DataAnnotations;

namespace PrintTrack.Models
{
    public class CreditSaleDto
    {
        public int SaleID { get; set; }

        public string? ClientName { get; set; }

        public decimal TotalAmount { get; set; }

        public decimal AmountPaid { get; set; }

        public decimal RemainingBalance { get; set; }

        public DateTime? DueDate { get; set; }

        public string? PaymentStatus { get; set; }

        public DateTime TransactionDate { get; set; }

        public int? DaysOverdue { get; set; }

        public int? DaysUntilDue { get; set; }
    }
}
