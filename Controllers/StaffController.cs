using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Models;
using PrintTrack.Services;
using System.Diagnostics;
using Rotativa.AspNetCore;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Staff")]
    public class StaffController : Controller
    {
        private readonly ILogger<StaffController> _logger;
        private readonly ApplicationDBContext _context;

        public StaffController(ILogger<StaffController> logger, ApplicationDBContext context)
        {
            _logger = logger;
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

        private IQueryable<Sales> ApplySalesOwnershipFilter(IQueryable<Sales> query, int currentUserId)
        {
            if (IsAdminOrOwner())
            {
                return query;
            }

            return query.Where(s => s.ProcessedBy == currentUserId);
        }

        private static bool IsVoidedOrCancelled(Sales sale)
        {
            return sale.Reversal != null
                || string.Equals(sale.ApprovalStatus, "Voided", StringComparison.OrdinalIgnoreCase);
        }

        private static decimal GetRealizedSaleAmount(Sales sale)
        {
            // Single source of truth shared with Admin Dashboard, Sales Reports and Analytics
            return CreditCollectionsController.GetRealizedSaleAmount(sale);
        }

        private static decimal GetRealizedTodaySaleAmount(Sales sale, DateTime today)
        {
            if (!string.Equals(sale.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase))
            {
                return sale.TransactionDate.Date == today ? sale.TotalAmount : 0m;
            }

            var hasLedger = (sale.CreditPayments != null && sale.CreditPayments.Count > 0)
                || (sale.CreditAdjustments != null && sale.CreditAdjustments.Count > 0);
            if (!hasLedger)
            {
                return sale.TransactionDate.Date == today && string.Equals(sale.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase)
                    ? sale.TotalAmount
                    : 0m;
            }

            var paidToday = sale.CreditPayments?
                .Where(p => p.PaymentDate.Date == today)
                .Sum(p => p.Amount) ?? 0m;
            return paidToday > sale.TotalAmount ? sale.TotalAmount : paidToday;
        }

        public IActionResult Sales()
        {
            return View("~/Views/Staff/Sales.cshtml");
        }
        public async Task<IActionResult> StaffSalesReport(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var currentUserId = 0;
            if (!IsAdminOrOwner() && !TryGetCurrentUserId(out currentUserId))
            {
                return Forbid();
            }

            var querySales = ApplySalesOwnershipFilter(
                _context.Sales
                    .Include(s => s.SalesDetails)
                    .ThenInclude(sd => sd.Item)
                    .ThenInclude(i => i.CategoryNavigation)
                    .Include(s => s.ProcessedByUser)
                    .Include(s => s.Reversal)
                        .ThenInclude(r => r!.ApprovedByUser)
                    .Include(s => s.CreditPayments)
                    .Include(s => s.CreditAdjustments)
                    .Include(s => s.CancellationRequests)
                    .AsQueryable(),
                currentUserId);

            var isFilterSubmitted = Request.Query.ContainsKey("startDate") ||
                                    Request.Query.ContainsKey("endDate") ||
                                    Request.Query.ContainsKey("paymentMethod");

            var hasPaymentMethod = !string.IsNullOrWhiteSpace(paymentMethod) &&
                                   !paymentMethod.Trim().Equals("All", StringComparison.OrdinalIgnoreCase);

            var validation = DateFilterValidator.Validate(
                startDate,
                endDate,
                hasOtherFilterSelected: hasPaymentMethod,
                requireAtLeastOneFilter: isFilterSubmitted);

            ViewBag.StartDateError = validation.StartDateError;
            ViewBag.EndDateError = validation.EndDateError;
            ViewBag.FilterGeneralError = validation.GeneralError;

            if (validation.IsValid)
            {
                if (startDate.HasValue)
                {
                    querySales = querySales.Where(s => s.TransactionDate.Date >= startDate.Value.Date);
                }

                if (endDate.HasValue)
                {
                    // Add one day to endDate to include the entire day
                    var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                    querySales = querySales.Where(s => s.TransactionDate <= endOfDay);
                }

                // Apply payment method filter only if specified
                if (hasPaymentMethod)
                {
                    querySales = querySales.Where(s => s.PaymentMethod == paymentMethod.Trim());
                }
            }

            var salesList = await querySales.OrderByDescending(s => s.TransactionDate).ToListAsync();

            // Exclude only officially voided/cancelled transactions (pending cancellation requests remain included until approved)
            var validSales = salesList.Where(s => !IsVoidedOrCancelled(s)).ToList();

            // Calculate statistics from valid (non-voided) transactions (Credit counts collected partial/paid amounts)
            var today = DateTime.Today;
            var totalSales = validSales.Sum(s => GetRealizedSaleAmount(s));
            var transactionCount = validSales.Count;
            var averageSale = transactionCount > 0 ? totalSales / transactionCount : 0m;
            var todaysSales = validSales.Sum(s => GetRealizedTodaySaleAmount(s, today));

            // Calculate payment method summaries from valid (non-voided) transactions
            var cashSales = validSales.Where(s => string.Equals(s.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalAmount);
            var gcashSales = validSales.Where(s => string.Equals(s.PaymentMethod, "GCash", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalAmount);
            var creditSales = validSales.Where(s => string.Equals(s.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase)).Sum(s => GetRealizedSaleAmount(s));

            var cashTransactions = validSales.Count(s => string.Equals(s.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase));
            var gcashTransactions = validSales.Count(s => string.Equals(s.PaymentMethod, "GCash", StringComparison.OrdinalIgnoreCase));
            var creditTransactions = validSales.Count(s => string.Equals(s.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase));

            // Set ViewBag values - Overall Stats
            ViewBag.TotalSales = totalSales.ToString("N2");
            ViewBag.TransactionCount = transactionCount;
            ViewBag.AverageSale = averageSale.ToString("N2");
            ViewBag.TodaySales = todaysSales.ToString("N2");
            ViewBag.StartDate = startDate;
            ViewBag.EndDate = endDate;
            ViewBag.PaymentMethod = paymentMethod ?? "";

            // Set ViewBag values - Payment Method Summary
            ViewBag.CashSales = cashSales.ToString("N2");
            ViewBag.GCashSales = gcashSales.ToString("N2");
            ViewBag.CreditSales = creditSales.ToString("N2");
            ViewBag.CashTransactions = $"{cashTransactions} transactions";
            ViewBag.GCashTransactions = $"{gcashTransactions} transactions";
            ViewBag.CreditTransactions = $"{creditTransactions} transactions";

            return View("~/Views/Staff/StaffSalesReport.cshtml", salesList);
        }


        public IActionResult StaffSalesReportPDF(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var currentUserId = 0;
            if (!IsAdminOrOwner() && !TryGetCurrentUserId(out currentUserId))
            {
                return Forbid();
            }

            var hasPaymentMethod = !string.IsNullOrWhiteSpace(paymentMethod) &&
                                   !paymentMethod.Trim().Equals("All", StringComparison.OrdinalIgnoreCase);

            var validation = DateFilterValidator.Validate(
                startDate,
                endDate,
                hasOtherFilterSelected: hasPaymentMethod,
                requireAtLeastOneFilter: false);

            if (!validation.IsValid)
            {
                return BadRequest(validation.GetCombinedMessage());
            }

            var querySales = ApplySalesOwnershipFilter(
                _context.Sales
                    .Include(s => s.SalesDetails)
                    .ThenInclude(sd => sd.Item)
                    .ThenInclude(i => i.CategoryNavigation)
                    .Include(s => s.ProcessedByUser)
                    .Include(s => s.Reversal)
                        .ThenInclude(r => r!.ApprovedByUser)
                    .Include(s => s.CreditPayments)
                    .Include(s => s.CreditAdjustments)
                    .Include(s => s.CancellationRequests)
                    .AsQueryable(),
                currentUserId);

            // Apply Start Date Filter
            if (startDate.HasValue)
            {
                querySales = querySales.Where(s =>
                    s.TransactionDate >= startDate.Value.Date);
            }

            // Apply End Date Filter
            if (endDate.HasValue)
            {
                var endOfDay = endDate.Value.Date
                    .AddDays(1)
                    .AddTicks(-1);

                querySales = querySales.Where(s =>
                    s.TransactionDate <= endOfDay);
            }

            // Apply Payment Method Filter
            if (!string.IsNullOrWhiteSpace(paymentMethod) &&
                !paymentMethod.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                paymentMethod = paymentMethod.Trim();

                querySales = querySales.Where(s =>
                    s.PaymentMethod == paymentMethod);
            }

            var salesList = querySales
                .OrderByDescending(s => s.TransactionDate)
                .ToList()
                .Where(s => !IsVoidedOrCancelled(s))
                .ToList();

            var viewModel = new SalesReportViewModel
            {
                Sales = salesList,
                StartDate = startDate,
                EndDate = endDate,
                PaymentMethod = paymentMethod ?? ""
            };

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Staff/StaffSalesReportPDF.cshtml", viewModel)
            {
                FileName = $"SalesReport_{DateTime.Now:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(10, 10, 10, 10)
            };
        }


        public async Task<IActionResult> TransactionHistory(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var currentUserId = 0;
            if (!IsAdminOrOwner() && !TryGetCurrentUserId(out currentUserId))
            {
                return Forbid();
            }

            var isFilterSubmitted = Request.Query.ContainsKey("startDate") ||
                                    Request.Query.ContainsKey("endDate") ||
                                    Request.Query.ContainsKey("paymentMethod");

            var hasPaymentMethod = !string.IsNullOrWhiteSpace(paymentMethod) &&
                                   !paymentMethod.Trim().Equals("All", StringComparison.OrdinalIgnoreCase);

            var validation = DateFilterValidator.Validate(
                startDate,
                endDate,
                hasOtherFilterSelected: hasPaymentMethod,
                requireAtLeastOneFilter: isFilterSubmitted);

            ViewBag.StartDateError = validation.StartDateError;
            ViewBag.EndDateError = validation.EndDateError;
            ViewBag.FilterGeneralError = validation.GeneralError;
            ViewBag.StartDate = startDate;
            ViewBag.EndDate = endDate;
            ViewBag.PaymentMethod = paymentMethod ?? "";

            var query = ApplySalesOwnershipFilter(
                _context.Sales
                    .Include(s => s.Reversal)
                    .Include(s => s.ApprovedByUser)
                    .Include(s => s.CreditPayments)
                    .Include(s => s.CreditAdjustments)
                    .Include(s => s.CancellationRequests)
                        .ThenInclude(r => r.RequestedByUser)
                    .Include(s => s.CancellationRequests)
                        .ThenInclude(r => r.ReviewedByUser)
                    .AsQueryable(),
                currentUserId);

            if (validation.IsValid)
            {
                if (startDate.HasValue)
                {
                    query = query.Where(s => s.TransactionDate >= startDate.Value.Date);
                }

                if (endDate.HasValue)
                {
                    var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                    query = query.Where(s => s.TransactionDate <= endOfDay);
                }

                if (hasPaymentMethod)
                {
                    var normalizedMethod = paymentMethod.Trim();
                    query = query.Where(s => s.PaymentMethod == normalizedMethod);
                }
            }

            var transcations = await query
                .OrderByDescending(s => s.TransactionDate)
                .ToListAsync();

            var validTransactions = transcations.Where(s => !IsVoidedOrCancelled(s)).ToList();
            ViewBag.ValidTransactionCount = validTransactions.Count;
            // Credit sales only count what has actually been collected (Paid / Partial payments)
            ViewBag.ValidTotalSales = validTransactions.Sum(s => GetRealizedSaleAmount(s));

            return View("~/Views/Staff/TransactionHistory.cshtml", transcations);
        }

        [HttpGet]
        public async Task<IActionResult> TransactionHistoryPDF(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var currentUserId = 0;
            if (!IsAdminOrOwner() && !TryGetCurrentUserId(out currentUserId))
            {
                return Forbid();
            }

            var hasPaymentMethod = !string.IsNullOrWhiteSpace(paymentMethod) &&
                                   !paymentMethod.Trim().Equals("All", StringComparison.OrdinalIgnoreCase);

            var validation = DateFilterValidator.Validate(
                startDate,
                endDate,
                hasOtherFilterSelected: hasPaymentMethod,
                requireAtLeastOneFilter: false);

            if (!validation.IsValid)
            {
                return BadRequest(validation.GetCombinedMessage());
            }

            var query = ApplySalesOwnershipFilter(
                _context.Sales
                    .Include(s => s.ProcessedByUser)
                    .Include(s => s.Reversal)
                    .Include(s => s.ApprovedByUser)
                    .Include(s => s.CreditPayments)
                    .Include(s => s.CreditAdjustments)
                    .Include(s => s.CancellationRequests)
                    .AsQueryable(),
                currentUserId);

            if (startDate.HasValue)
            {
                query = query.Where(s => s.TransactionDate >= startDate.Value.Date);
            }

            if (endDate.HasValue)
            {
                var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(s => s.TransactionDate <= endOfDay);
            }

            if (hasPaymentMethod)
            {
                var normalizedMethod = paymentMethod.Trim();
                query = query.Where(s => s.PaymentMethod == normalizedMethod);
            }

            var transactions = await query
                .OrderByDescending(s => s.TransactionDate)
                .ToListAsync();

            var validTransactions = transactions.Where(s => !IsVoidedOrCancelled(s)).ToList();
            ViewBag.ValidTransactionCount = validTransactions.Count;
            ViewBag.ValidTotalSales = validTransactions.Sum(s => GetRealizedSaleAmount(s));

            var viewModel = new SalesReportViewModel
            {
                Sales = transactions,
                StartDate = startDate,
                EndDate = endDate,
                PaymentMethod = paymentMethod ?? ""
            };

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Staff/TransactionHistoryPDF.cshtml", viewModel)
            {
                FileName = $"TransactionHistory_{DateTime.Now:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(10, 10, 10, 10)
            };
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestCancellation([FromBody] SaleCancellationSubmission? request)
        {
            if (request == null || request.SaleId <= 0)
            {
                return BadRequest(new { success = false, message = "Invalid cancellation request." });
            }

            if (!TryGetCurrentUserId(out var currentUserId))
            {
                return Forbid();
            }

            var trimmedReason = request.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedReason) || trimmedReason.Length < 3)
            {
                return BadRequest(new { success = false, message = "Please enter a cancellation reason (at least 3 characters)." });
            }

            if (trimmedReason.Length > 255)
            {
                return BadRequest(new { success = false, message = "Cancellation reason cannot exceed 255 characters." });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Lock the sale row so duplicate or concurrent cancellation requests serialize cleanly
                var sale = await _context.Sales
                    .FromSqlRaw("SELECT * FROM `Sales` WHERE `SaleID` = {0} FOR UPDATE", request.SaleId)
                    .AsNoTracking()
                    .FirstOrDefaultAsync();

                if (sale == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new { success = false, message = "Transaction not found." });
                }

                if (sale.ProcessedBy != currentUserId)
                {
                    await transaction.RollbackAsync();
                    return Forbid();
                }

                var alreadyVoided = await _context.SaleReversals
                    .AsNoTracking()
                    .AnyAsync(r => r.OriginalSaleID == sale.SaleID);

                if (alreadyVoided || string.Equals(sale.ApprovalStatus, "Voided", StringComparison.OrdinalIgnoreCase))
                {
                    await transaction.RollbackAsync();
                    return Conflict(new { success = false, message = $"Transaction #{sale.SaleID} has already been voided/cancelled." });
                }

                if (string.Equals(sale.ApprovalStatus, "Approved", StringComparison.OrdinalIgnoreCase))
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new { success = false, message = "Transactions already approved by Admin cannot be cancelled." });
                }

                if (string.Equals(sale.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(sale.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new { success = false, message = "Paid credit transactions cannot be cancelled." });
                }

                var existingRequest = await _context.SaleCancellationRequests
                    .AsNoTracking()
                    .OrderByDescending(r => r.RequestedAt)
                    .FirstOrDefaultAsync(r => r.SaleID == sale.SaleID);

                if (existingRequest != null)
                {
                    await transaction.RollbackAsync();
                    var conflictMsg = existingRequest.Status == "Rejected"
                        ? $"A cancellation request for Transaction #{sale.SaleID} was already rejected by Admin and cannot be requested again."
                        : $"A cancellation request for Transaction #{sale.SaleID} is already {existingRequest.Status.ToLowerInvariant()}.";
                    return Conflict(new { success = false, message = conflictMsg });
                }

                var now = DateTime.Now;
                var cancellationRequest = new SaleCancellationRequest
                {
                    SaleID = sale.SaleID,
                    RequestedByUserId = currentUserId,
                    Reason = trimmedReason,
                    Status = "Pending",
                    RequestedAt = now
                };

                _context.SaleCancellationRequests.Add(cancellationRequest);
                await _context.SaveChangesAsync();

                _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                    actor: User,
                    action: $"Requested cancellation for sale #{sale.SaleID} ({sale.TotalAmount:N2}). Reason: {trimmedReason}",
                    entityType: "SaleCancellationRequest",
                    entityId: sale.SaleID.ToString(),
                    reason: trimmedReason,
                    beforeValues: new
                    {
                        sale.PaymentStatus,
                        CancellationStatus = "None"
                    },
                    afterValues: new
                    {
                        RequestId = cancellationRequest.SaleCancellationRequestID,
                        CancellationStatus = "Pending",
                        RequestedByUserId = currentUserId,
                        RequestedAt = now
                    },
                    timestamp: now,
                    explicitUserId: currentUserId));

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Json(new
                {
                    success = true,
                    message = $"Cancellation request for Sale #{sale.SaleID} submitted for Admin approval.",
                    requestId = cancellationRequest.SaleCancellationRequestID
                });
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = "An error occurred while submitting the cancellation request."
                });
            }
        }

        public async Task<IActionResult> TransactionDetails(int id)
        {
            var currentUserId = 0;
            if (!IsAdminOrOwner() && !TryGetCurrentUserId(out currentUserId))
            {
                return Forbid();
            }

            if (id <= 0)
            {
                return NotFound();
            }

            var sale = await ApplySalesOwnershipFilter(
                    _context.Sales
                        .Include(s => s.SalesDetails)
                        .ThenInclude(sd => sd.Item)
                        .Include(s => s.ProcessedByUser)
                        .Include(s => s.Reversal)
                            .ThenInclude(r => r!.ApprovedByUser)
                        .Include(s => s.ApprovedByUser)
                        .Include(s => s.CreditPayments)
                            .ThenInclude(p => p.RecordedByUser)
                        .Include(s => s.CreditAdjustments)
                            .ThenInclude(a => a.ApprovedByUser)
                        .Include(s => s.CancellationRequests)
                            .ThenInclude(r => r.RequestedByUser)
                        .Include(s => s.CancellationRequests)
                            .ThenInclude(r => r.ReviewedByUser)
                        .Where(s => s.SaleID == id),
                    currentUserId)
                .FirstOrDefaultAsync();
            if (sale == null)
            {
                return NotFound();
            }
            return View("~/Views/Staff/TransactionDetails.cshtml", sale);
        }

        [HttpGet]
        public async Task<IActionResult> DownloadReceipt(int id)
        {
            var currentUserId = 0;
            if (!IsAdminOrOwner() && !TryGetCurrentUserId(out currentUserId))
            {
                return Forbid();
            }

            if (id <= 0)
            {
                return NotFound();
            }

            var sale = await ApplySalesOwnershipFilter(
                    _context.Sales
                        .Include(s => s.SalesDetails)
                        .ThenInclude(sd => sd.Item)
                        .Include(s => s.ProcessedByUser)
                        .Include(s => s.Reversal)
                        .Include(s => s.CreditPayments)
                        .Where(s => s.SaleID == id),
                    currentUserId)
                .FirstOrDefaultAsync();

            if (sale == null)
            {
                return NotFound();
            }

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Staff/TransactionReceiptPDF.cshtml", sale)
            {
                FileName = $"Receipt_Sale_{sale.SaleID}_{sale.TransactionDate:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A5,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Portrait,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(10, 10, 10, 10)
            };
        }


        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }

    public class SaleCancellationSubmission
    {
        public int SaleId { get; set; }
        public string Reason { get; set; } = string.Empty;
    }
}
