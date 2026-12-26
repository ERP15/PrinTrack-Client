using System;
using System.Collections.Generic;

namespace PrintTrack.Models
{
    public class SaleRequest
    {
        public string? IdempotencyKey { get; set; }
        public decimal GrandTotal { get; set; }
        public string PaymentMethod { get; set; } = "Cash"; // Cash, GCash, Credit
        public string? ClientName { get; set; } // Changed from CustomerName to ClientName
        public DateTime? DueDate { get; set; }
        
        // NEW: Track which service type is being used (or null for mixed/retail)
        public string? CurrentServiceType { get; set; }
        
        public List<SalesDetails> CartItems { get; set; } = new List<SalesDetails>();
    }
}