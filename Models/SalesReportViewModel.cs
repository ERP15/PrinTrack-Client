using System;
using System.Collections.Generic;

namespace PrintTrack.Models
{
    public class SalesReportViewModel
    {

        public List<Sales> Sales { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string PaymentMethod { get; set; }

    }
}
