using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Models;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin,Owner")]
    public class CreditCollectionsController : Controller
    {
        private readonly ApplicationDBContext _context;

        public CreditCollectionsController(ApplicationDBContext context)
        {
            _context = context;
        }

        private bool IsAdminOrOwner()
        {
            return User.IsInRole("Admin") || User.IsInRole("Owner");
        }

        private bool TryGetCurrentUserId(out int userId)
        {
            var userIdClaim = User.FindFirst("UserId")?.Value;
            return int.TryParse(userIdClaim, out userId);
        }

        public static bool IsVoidedOrCancelled(Sales sale)
        {
            return sale.Reversal != null
                || string.Equals(sale.ApprovalStatus?.Trim(), "Voided", StringComparison.OrdinalIgnoreCase);
        }

        public static decimal GetCollectedCreditAmount(Sales sale)
        {
            if (IsVoidedOrCancelled(sale))
            {
                return 0m;
            }

            var adjustments = sale.CreditAdjustments?.Sum(a => a.AdjustmentAmount) ?? 0m;
            var effectiveTotal = Math.Max(0m, Math.Round(sale.TotalAmount + adjustments, 2, MidpointRounding.AwayFromZero));
            var status = sale.PaymentStatus?.Trim();

            if (string.Equals(status, "Paid", StringComparison.OrdinalIgnoreCase))
            {
                return effectiveTotal;
            }

            if (string.Equals(status, "Partial", StringComparison.OrdinalIgnoreCase))
            {
                var partialPaid = Math.Round(sale.CreditPayments?.Sum(p => p.Amount) ?? 0m, 2, MidpointRounding.AwayFromZero);
                return Math.Clamp(partialPaid, 0m, effectiveTotal);
            }

            return 0m;
        }

        public static decimal CalculateOutstandingBalance(
            Sales sale,
            decimal totalPaid,
            decimal totalAdjustments,
            bool isVoided,
            bool hasLedger)
        {
            if (isVoided)
            {
                return 0m;
            }

            if (string.Equals(sale.PaymentStatus?.Trim(), "Paid", StringComparison.OrdinalIgnoreCase))
            {
                return 0m;
            }

            var remaining = Math.Round(sale.TotalAmount - totalPaid + totalAdjustments, 2, MidpointRounding.AwayFromZero);
            return remaining < 0m ? 0m : remaining;
        }

        public static decimal GetOutstandingCreditBalance(Sales sale)
        {
            if (IsVoidedOrCancelled(sale))
            {
                return 0m;
            }

            if (string.Equals(sale.PaymentStatus?.Trim(), "Paid", StringComparison.OrdinalIgnoreCase))
            {
                return 0m;
            }

            var adjustments = sale.CreditAdjustments?.Sum(a => a.AdjustmentAmount) ?? 0m;
            var collected = GetCollectedCreditAmount(sale);
            var remaining = Math.Round(sale.TotalAmount - collected + adjustments, 2, MidpointRounding.AwayFromZero);
            return remaining < 0m ? 0m : remaining;
        }

        /// <summary>
        /// Total Credit Sales = original TotalAmount of every recorded (non-voided) credit sale,
        /// regardless of Paid / Partial / Unpaid status. One amount per sale, so multiple
        /// collection payments on the same sale can never be counted twice.
        /// Independent from Total Collected and from remaining balances.
        /// </summary>
        public static decimal GetTotalCreditSalesAmount(IEnumerable<Sales> creditSales)
        {
            return creditSales
                .Where(s => !IsVoidedOrCancelled(s))
                .GroupBy(s => s.SaleID)
                .Sum(g => g.First().TotalAmount);
        }

        public static decimal GetRealizedSaleAmount(Sales sale)
        {
            if (IsVoidedOrCancelled(sale))
            {
                return 0m;
            }

            if (!string.Equals(sale.PaymentMethod?.Trim(), "Credit", StringComparison.OrdinalIgnoreCase))
            {
                return sale.TotalAmount;
            }

            return GetCollectedCreditAmount(sale);
        }

        [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> Index(string tab = "unpaid")
        {
            var currentUserId = 0;
            if (!IsAdminOrOwner() && !TryGetCurrentUserId(out currentUserId))
            {
                return Forbid();
            }

            var query = _context.Sales
                .AsNoTracking()
                .Include(s => s.Reversal)
                .Include(s => s.CreditPayments)
                .Include(s => s.CreditAdjustments)
                .Where(s => s.PaymentMethod == "Credit" && s.Reversal == null && (s.ApprovalStatus == null || s.ApprovalStatus != "Voided"));

            if (!IsAdminOrOwner())
            {
                query = query.Where(s => s.ProcessedBy == currentUserId);
            }

            var salesList = await query
                .OrderBy(s => s.DueDate)
                .ToListAsync();

            var today = DateTime.Now.Date;
            var creditSales = salesList
                .Where(s => !IsVoidedOrCancelled(s))
                .Select(s =>
                {
                    var collected = GetCollectedCreditAmount(s);
                    var outstanding = GetOutstandingCreditBalance(s);
                    var normalizedStatus = string.Equals(s.PaymentStatus?.Trim(), "Paid", StringComparison.OrdinalIgnoreCase)
                        ? "Paid"
                        : string.Equals(s.PaymentStatus?.Trim(), "Partial", StringComparison.OrdinalIgnoreCase)
                            ? "Partial"
                            : "Unpaid";

                    return new CreditSaleDto
                    {
                        SaleID = s.SaleID,
                        ClientName = s.ClientName,
                        TotalAmount = s.TotalAmount,
                        AmountPaid = collected > s.TotalAmount ? s.TotalAmount : collected,
                        RemainingBalance = outstanding,
                        DueDate = s.DueDate,
                        PaymentStatus = normalizedStatus,
                        TransactionDate = s.TransactionDate,
                        DaysOverdue = outstanding > 0m && s.DueDate.HasValue && s.DueDate.Value.Date < today
                            ? (int)(today - s.DueDate.Value.Date).TotalDays
                            : (int?)null,
                        DaysUntilDue = outstanding > 0m && s.DueDate.HasValue && s.DueDate.Value.Date > today
                            ? (int)(s.DueDate.Value.Date - today).TotalDays
                            : (int?)null
                    };
                })
                .ToList();

            ViewBag.ActiveTab = tab;
            return View("~/Views/Admin/CreditCollections.cshtml", creditSales);
        }
    }
}
