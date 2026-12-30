using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Services;
using PrintTrack.Models;
using Rotativa.AspNetCore;
using System.Net.Mail;
using System.Text;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin,Owner")]
    public class AdminController : Controller
    {
        private readonly ApplicationDBContext _context;

        public AdminController(ApplicationDBContext context)
        {
            _context = context;
        }

        private static bool IsVoidedOrCancelled(Sales sale)
        {
            return sale.Reversal != null
                || string.Equals(sale.ApprovalStatus, "Voided", StringComparison.OrdinalIgnoreCase);
        }

        private static decimal GetRealizedSaleAmount(Sales sale)
        {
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

        private IQueryable<Sales> GetValidSalesQuery()
        {
            return _context.Sales
                .Where(s => s.Reversal == null && (s.ApprovalStatus == null || s.ApprovalStatus != "Voided"));
        }

        private decimal GetTotalCreditSalesAmount()
        {
            var creditSales = _context.Sales
                .AsNoTracking()
                .Include(s => s.Reversal)
                .Where(s => s.PaymentMethod == "Credit" && s.Reversal == null && (s.ApprovalStatus == null || s.ApprovalStatus != "Voided"))
                .ToList();

            return CreditCollectionsController.GetTotalCreditSalesAmount(creditSales);
        }

        [HttpGet]
        [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult GetTotalCreditSales()
        {
            var totalCreditSales = GetTotalCreditSalesAmount();
            return Json(new
            {
                success = true,
                totalCreditSales,
                formattedTotalCreditSales = totalCreditSales.ToString("N2")
            });
        }

        [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Dashboard()
        {
            var allInventory = _context.Inventory.Include(i => i.CategoryNavigation).ToList();
            var today = DateTime.Now;
            var thirtyDaysFromNow = today.AddDays(30);

            // Get active (non-voided) credit sales data with payment & adjustment ledgers
            var creditSales = _context.Sales
                .AsNoTracking()
                .Include(s => s.Reversal)
                .Include(s => s.CreditPayments)
                .Include(s => s.CreditAdjustments)
                .Where(s => s.PaymentMethod == "Credit" && s.Reversal == null && (s.ApprovalStatus == null || s.ApprovalStatus != "Voided"))
                .ToList();

            var creditBalances = creditSales.ToDictionary(
                s => s.SaleID,
                s => CreditCollectionsController.GetOutstandingCreditBalance(s));

            var upcomingCollections = creditSales
                .Where(s => s.DueDate > today && s.DueDate <= thirtyDaysFromNow && creditBalances[s.SaleID] > 0m)
                .OrderBy(s => s.DueDate)
                .ToList();

            var overdueCollections = creditSales
                .Where(s => s.DueDate < today && creditBalances[s.SaleID] > 0m)
                .OrderBy(s => s.DueDate)
                .ToList();

            var dashboardData = new
            {
                TotalInventoryValue = allInventory.Sum(i => i.Quantity * i.UnitPrice),
                TotalSales = _context.Sales
                    .Include(s => s.ProcessedByUser)
                    .Include(s => s.Reversal)
                    .Include(s => s.CreditPayments)
                    .Include(s => s.CreditAdjustments)
                    .AsNoTracking()
                    .ToList()
                    .Where(s => !IsVoidedOrCancelled(s))
                    .Sum(s => GetRealizedSaleAmount(s)),
                TotalItems = allInventory.Sum(i => i.Quantity),
                LowStockItems = allInventory.Count(i => (i.Status ?? "Active") == "Low Stock"),
                ActiveItems = allInventory.Count(i => (i.Status ?? "Active") == "Active"),
                RecentSales = _context.Sales
                                    .Include(s => s.ProcessedByUser)
                                    .Include(s => s.Reversal)
                                    .OrderByDescending(s => s.TransactionDate)
                                    .Take(10)
                                    .Select(s => new
                                    {
                                        s.SaleID,
                                        s.TransactionDate,
                                        s.TotalAmount,
                                        PaymentMethod = s.PaymentMethod ?? "(unknown)",
                                        IsVoided = s.Reversal != null || s.ApprovalStatus == "Voided",
                                        PaymentStatus = s.PaymentStatus ?? "Unpaid",
                                        ProcessedByUsername = s.ProcessedByUser.username ?? "Unknown"
                                    }).ToList(),
                LowStockList = allInventory.Where(i => (i.Status ?? "Active") == "Low Stock").Take(5).ToList(),
                UpcomingCollections = upcomingCollections.Select(s => new
                {
                    s.SaleID,
                    s.ClientName,
                    s.TotalAmount,
                    s.DueDate,
                    DaysUntilDue = (s.DueDate - today)?.Days ?? 0,
                    s.PaymentStatus
                }).ToList(),
                OverdueCollections = overdueCollections.Select(s => new
                {
                    s.SaleID,
                    s.ClientName,
                    s.TotalAmount,
                    s.DueDate,
                    DaysOverdue = (today - s.DueDate)?.Days ?? 0,
                    s.PaymentStatus
                }).ToList(),
                TotalCreditSales = CreditCollectionsController.GetTotalCreditSalesAmount(creditSales),
                TotalCollectedAmount = creditSales.Sum(s => CreditCollectionsController.GetCollectedCreditAmount(s))
            };

            return View("~/Views/Admin/Dashboard.cshtml", dashboardData);
        }

        public IActionResult Inventory()
        {
            return RedirectToAction("InventoryItems", "Inventory");
        }

        public IActionResult SalesReports(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var querySales = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .Include(s => s.ProcessedByUser)
                .Include(s => s.ApprovedByUser)
                .Include(s => s.Reversal)
                    .ThenInclude(r => r!.ApprovedByUser)
                .Include(s => s.CreditPayments)
                .Include(s => s.CreditAdjustments)
                .Include(s => s.CancellationRequests)
                    .ThenInclude(r => r.RequestedByUser)
                .Include(s => s.CancellationRequests)
                    .ThenInclude(r => r.ReviewedByUser)
                .AsQueryable();

            var isFilterSubmitted = Request.Query.ContainsKey("startDate") ||
                                    Request.Query.ContainsKey("endDate") ||
                                    Request.Query.ContainsKey("paymentMethod");

            var validation = DateFilterValidator.Validate(
                startDate,
                endDate,
                hasOtherFilterSelected: !string.IsNullOrWhiteSpace(paymentMethod),
                requireAtLeastOneFilter: isFilterSubmitted);

            ViewBag.StartDateError = validation.StartDateError;
            ViewBag.EndDateError = validation.EndDateError;
            ViewBag.FilterGeneralError = validation.GeneralError;

            if (validation.IsValid)
            {
                // Apply date filters
                if (startDate.HasValue)
                {
                    querySales = querySales.Where(s => s.TransactionDate.Date >= startDate.Value.Date);
                }

                if (endDate.HasValue)
                {
                    // Add one day to endDate to include the entire day
                    var endDatePlusOne = endDate.Value.AddDays(1).Date;
                    querySales = querySales.Where(s => s.TransactionDate.Date < endDatePlusOne);
                }

                // Apply payment method filter only if specified
                if (!string.IsNullOrWhiteSpace(paymentMethod))
                {
                    querySales = querySales.Where(s => s.PaymentMethod == paymentMethod);
                }
            }

            if (!startDate.HasValue && !endDate.HasValue)
            {
                ViewBag.Warning = "Please select a date range to filter the sales reports.";
            }

            var salesReports = querySales
                               .OrderByDescending(s => s.TransactionDate)
                               .ToList();

            var validSales = salesReports.Where(s => !IsVoidedOrCancelled(s)).ToList();
            var today = DateTime.Today;

            var totalSales = validSales.Sum(s => GetRealizedSaleAmount(s));
            var transactionCount = validSales.Count;
            var averageSale = transactionCount > 0 ? totalSales / transactionCount : 0m;
            var todaysSales = validSales.Sum(s => GetRealizedTodaySaleAmount(s, today));

            var cashSales = validSales
                .Where(s => string.Equals(s.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase))
                .Sum(s => s.TotalAmount);
            var gcashSales = validSales
                .Where(s => string.Equals(s.PaymentMethod, "GCash", StringComparison.OrdinalIgnoreCase))
                .Sum(s => s.TotalAmount);
            var creditSales = validSales
                .Where(s => string.Equals(s.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase))
                .Sum(s => GetRealizedSaleAmount(s));

            var cashTransactions = validSales
                .Count(s => string.Equals(s.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase));
            var gcashTransactions = validSales
                .Count(s => string.Equals(s.PaymentMethod, "GCash", StringComparison.OrdinalIgnoreCase));
            var creditTransactions = validSales
                .Count(s => string.Equals(s.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase));

            ViewBag.TotalSales = totalSales.ToString("N2");
            ViewBag.TransactionCount = transactionCount;
            ViewBag.AverageSale = averageSale.ToString("N2");
            ViewBag.TodaySales = todaysSales.ToString("N2");

            ViewBag.CashSales = cashSales.ToString("N2");
            ViewBag.GCashSales = gcashSales.ToString("N2");
            ViewBag.CreditSales = creditSales.ToString("N2");
            ViewBag.CashTransactions = $"{cashTransactions} transactions";
            ViewBag.GCashTransactions = $"{gcashTransactions} transactions";
            ViewBag.CreditTransactions = $"{creditTransactions} transactions";

            ViewBag.StartDate = startDate;
            ViewBag.EndDate = endDate;
            ViewBag.PaymentMethod = paymentMethod ?? "";
            
            return View("~/Views/Admin/SalesReports.cshtml", salesReports);
        }

        public IActionResult SalesReportPDF(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var validation = DateFilterValidator.Validate(
                startDate,
                endDate,
                hasOtherFilterSelected: !string.IsNullOrWhiteSpace(paymentMethod),
                requireAtLeastOneFilter: false);

            if (!validation.IsValid)
            {
                return BadRequest(validation.GetCombinedMessage());
            }

            var querySalesPDF = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .Include(s => s.ProcessedByUser)
                .Include(s => s.Reversal)
                    .ThenInclude(r => r!.ApprovedByUser)
                .AsQueryable();

            if (startDate.HasValue)
            {
                querySalesPDF = querySalesPDF.Where(s => s.TransactionDate.Date >= startDate.Value.Date);
            }

            if (endDate.HasValue)
            {
                querySalesPDF = querySalesPDF.Where(s => s.TransactionDate.Date <= endDate.Value.Date);
            }

            if (!startDate.HasValue && !endDate.HasValue)
            {
                ViewBag.Warning = "Please select a date range to filter the sales reports.";
            }
            
            // ? FIX: Only filter by payment method if it's NOT empty (empty = all payment methods)
            if (!string.IsNullOrWhiteSpace(paymentMethod))
            {
                querySalesPDF = querySalesPDF.Where(s => s.PaymentMethod == paymentMethod);
            }

            var salesReports = querySalesPDF
                .Where(s => s.Reversal == null && (s.ApprovalStatus == null || s.ApprovalStatus != "Voided"))
                .OrderByDescending(s => s.TransactionDate)
                .ToList();

            var viewModel = new SalesReportViewModel
            {
                Sales = salesReports,
                StartDate = startDate,
                EndDate = endDate,
                PaymentMethod = paymentMethod
            };

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Admin/SalesReportPDF.cshtml", viewModel)
            {
                FileName = $"SalesReport_{DateTime.Now:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(20, 20, 40, 20),
                CustomSwitches = "--footer-center \"Page [page] of [topage]\" --footer-font-size \"10\" --footer-spacing 5 --footer-line"
            };
        }

        public sealed class InventoryCategorySummary
        {
            public string Key { get; init; } = string.Empty;
            public string Name { get; init; } = string.Empty;
            public string IconClass { get; init; } = string.Empty;
            public string CardVariantClass { get; init; } = string.Empty;
            public int TotalItems { get; init; }
            public decimal TotalSales { get; init; }
        }

        private static string GetSalesCategoryBucket(string? serviceType)
        {
            var normalized = serviceType?.Trim();
            if (string.Equals(normalized, "Printing", StringComparison.OrdinalIgnoreCase))
            {
                return "printing";
            }

            if (string.Equals(normalized, "Photocopy", StringComparison.OrdinalIgnoreCase))
            {
                return "photocopy";
            }

            if (string.Equals(normalized, "Lamination", StringComparison.OrdinalIgnoreCase))
            {
                return "lamination";
            }

            if (string.Equals(normalized, "Wholesale Printing Service", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(normalized) && normalized.Contains("Wholesale", StringComparison.OrdinalIgnoreCase)))
            {
                return "wholesale";
            }

            return "retail";
        }

        public IActionResult InventoryReports(string status, string category)
        {
            var queryInventory = _context.Inventory
                .Include(i => i.CategoryNavigation)
                .AsQueryable();

            if (!string.IsNullOrEmpty(status))
            {
                queryInventory = queryInventory.Where(i => i.Status == status);
            }

            var allStatusFilteredItems = queryInventory
                .OrderBy(i => i.Category)
                .ThenBy(i => i.Size)
                .ThenBy(i => i.Layer)
                .ThenBy(i => i.Color)
                .ThenBy(i => i.ItemName)
                .ToList();

            var selectedCategoryLabel = string.Empty;
            var inventoryReports = allStatusFilteredItems;
            if (PaperVariantCatalog.TryParseReportCategoryKey(category, out var selectedCategoryKey))
            {
                inventoryReports = allStatusFilteredItems
                    .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == selectedCategoryKey)
                    .ToList();

                selectedCategoryLabel = selectedCategoryKey switch
                {
                    "printing" => "Printing",
                    "photocopy" => "Photocopy",
                    "lamination" => "Lamination",
                    "wholesale" => "Wholesale Printing Service",
                    _ => "Retail Products"
                };
            }

            // Strict single-category mapping so no inventory item ever appears in multiple categories
            var itemPrimaryKeysById = inventoryReports.ToDictionary(
                i => i.ItemID,
                i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i));

            var itemCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["retail"] = 0,
                ["printing"] = 0,
                ["photocopy"] = 0,
                ["lamination"] = 0,
                ["wholesale"] = 0
            };

            foreach (var primaryKey in itemPrimaryKeysById.Values)
            {
                if (itemCounts.ContainsKey(primaryKey))
                {
                    itemCounts[primaryKey]++;
                }
            }

            // Calculate realized sales per category from non-voided transactions without double-counting credit collections
            var salesTotals = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
            {
                ["retail"] = 0m,
                ["printing"] = 0m,
                ["photocopy"] = 0m,
                ["lamination"] = 0m,
                ["wholesale"] = 0m
            };

            var validSales = _context.Sales
                .AsNoTracking()
                .Include(s => s.Reversal)
                .Include(s => s.CreditPayments)
                .Include(s => s.CreditAdjustments)
                .Include(s => s.SalesDetails)
                .Where(s => s.Reversal == null && (s.ApprovalStatus == null || s.ApprovalStatus != "Voided"))
                .ToList();

            foreach (var sale in validSales)
            {
                if (CreditCollectionsController.IsVoidedOrCancelled(sale))
                {
                    continue;
                }

                var realizedSaleAmount = CreditCollectionsController.GetRealizedSaleAmount(sale);
                if (realizedSaleAmount <= 0m || sale.SalesDetails == null || sale.SalesDetails.Count == 0)
                {
                    continue;
                }

                var detailsSubTotal = sale.SalesDetails.Sum(d => d.SubTotal);
                if (detailsSubTotal <= 0m)
                {
                    continue;
                }

                foreach (var detail in sale.SalesDetails)
                {
                    var bucket = GetSalesCategoryBucket(detail.ServiceType);
                    var realizedLineAmount = realizedSaleAmount == detailsSubTotal
                        ? detail.SubTotal
                        : detail.SubTotal * (realizedSaleAmount / detailsSubTotal);

                    salesTotals[bucket] += realizedLineAmount;
                }
            }

            ViewBag.Categories = PaperVariantCatalog.ReportCategories.ToList();
            ViewBag.SelectedStatus = status ?? string.Empty;
            ViewBag.SelectedCategory = selectedCategoryLabel;
            ViewBag.ItemServiceGroups = itemPrimaryKeysById;
            ViewBag.CategorySummaries = new List<InventoryCategorySummary>
            {
                new()
                {
                    Key = "retail",
                    Name = "Retail Products",
                    IconClass = "fa-solid fa-boxes-stacked",
                    CardVariantClass = "",
                    TotalItems = itemCounts["retail"],
                    TotalSales = Math.Round(salesTotals["retail"], 2, MidpointRounding.AwayFromZero)
                },
                new()
                {
                    Key = "printing",
                    Name = "Printing",
                    IconClass = "fa-solid fa-print",
                    CardVariantClass = "success",
                    TotalItems = itemCounts["printing"],
                    TotalSales = Math.Round(salesTotals["printing"], 2, MidpointRounding.AwayFromZero)
                },
                new()
                {
                    Key = "photocopy",
                    Name = "Photocopy",
                    IconClass = "fa-solid fa-copy",
                    CardVariantClass = "warning",
                    TotalItems = itemCounts["photocopy"],
                    TotalSales = Math.Round(salesTotals["photocopy"], 2, MidpointRounding.AwayFromZero)
                },
                new()
                {
                    Key = "lamination",
                    Name = "Lamination",
                    IconClass = "fa-solid fa-layer-group",
                    CardVariantClass = "danger",
                    TotalItems = itemCounts["lamination"],
                    TotalSales = Math.Round(salesTotals["lamination"], 2, MidpointRounding.AwayFromZero)
                },
                new()
                {
                    Key = "wholesale",
                    Name = "Wholesale Printing Service",
                    IconClass = "fa-solid fa-boxes-stacked",
                    CardVariantClass = "",
                    TotalItems = itemCounts["wholesale"],
                    TotalSales = Math.Round(salesTotals["wholesale"], 2, MidpointRounding.AwayFromZero)
                }
            };

            return View("~/Views/Admin/InventoryReports.cshtml", inventoryReports);
        }

        [HttpGet]
        public IActionResult InventoryReportPDF(string? status = null, string? category = null)
        {
            var queryInventory = _context.Inventory
                .AsNoTracking()
                .Include(i => i.CategoryNavigation)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
            {
                queryInventory = queryInventory.Where(i => i.Status == status);
            }

            var inventoryItems = queryInventory
                .OrderBy(i => i.Category)
                .ThenBy(i => i.Size)
                .ThenBy(i => i.Layer)
                .ThenBy(i => i.Color)
                .ThenBy(i => i.ItemName)
                .ToList();

            if (PaperVariantCatalog.TryParseReportCategoryKey(category, out var selectedCategoryKey))
            {
                inventoryItems = inventoryItems
                    .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == selectedCategoryKey)
                    .ToList();
            }

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Admin/InventoryReportPDF.cshtml", inventoryItems)
            {
                FileName = $"InventoryReport_{DateTime.Now:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(20, 20, 40, 20),
                CustomSwitches = "--footer-center \"Page [page] of [topage]\" --footer-font-size \"10\" --footer-spacing 5 --footer-line"
            };
        }

        public IActionResult User_Management()
        {
            var users = _context.Users
                .Where(u => !u.IsDeleted)
                .ToList();

            return View("~/Views/Admin/User_Management/UserManagement.cshtml", users);
        }


        public IActionResult CreditCollections(string tab = "unpaid")
        {
            return RedirectToAction("Index", "CreditCollections", new { tab });
        }

        public async Task<IActionResult> AuditLogs(DateTime? startDate, DateTime? endDate)
        {
            var isFilterSubmitted = Request.Query.ContainsKey("startDate") ||
                                    Request.Query.ContainsKey("endDate");

            var validation = DateFilterValidator.Validate(
                startDate,
                endDate,
                hasOtherFilterSelected: false,
                requireAtLeastOneFilter: isFilterSubmitted);

            ViewBag.StartDateError = validation.StartDateError;
            ViewBag.EndDateError = validation.EndDateError;
            ViewBag.FilterGeneralError = validation.GeneralError;

            var logs = validation.IsValid
                ? BuildAuditLogQuery(startDate, endDate)
                : BuildAuditLogQuery(null, null);

            ViewBag.StartDate = startDate;
            ViewBag.EndDate = endDate;
            return View("~/Views/Admin/AuditLogs.cshtml", await logs.ToListAsync());
        }

        public async Task<IActionResult> ExportAuditLogsToExcel(DateTime? startDate, DateTime? endDate)
        {
            var validation = DateFilterValidator.Validate(startDate, endDate, false, false);
            if (!validation.IsValid)
            {
                return BadRequest(validation.GetCombinedMessage());
            }

            var logs = await BuildAuditLogQuery(startDate, endDate).ToListAsync();
            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Audit Logs");
            worksheet.Cell(1, 1).Value = "Date and Time";
            worksheet.Cell(1, 2).Value = "User";
            worksheet.Cell(1, 3).Value = "Action";

            for (var index = 0; index < logs.Count; index++)
            {
                var row = index + 2;
                var log = logs[index];
                worksheet.Cell(row, 1).Value = log.DateTime;
                worksheet.Cell(row, 1).Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
                worksheet.Cell(row, 2).Value = log.User?.username ?? log.Username ?? "System";
                worksheet.Cell(row, 3).Value = log.Action ?? string.Empty;
            }

            worksheet.Row(1).Style.Font.Bold = true;
            worksheet.Columns().AdjustToContents();
            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return File(stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"AuditLogs_{DateTime.Now:yyyyMMddHHmmss}.xlsx");
        }

        public async Task<IActionResult> ExportAuditLogsToCsv(DateTime? startDate, DateTime? endDate)
        {
            var validation = DateFilterValidator.Validate(startDate, endDate, false, false);
            if (!validation.IsValid)
            {
                return BadRequest(validation.GetCombinedMessage());
            }

            var logs = await BuildAuditLogQuery(startDate, endDate).ToListAsync();
            var csv = new StringBuilder("Date and Time,User,Action\r\n");
            foreach (var log in logs)
            {
                csv.AppendLine(string.Join(",",
                    CsvValue(log.DateTime.ToString("yyyy-MM-dd HH:mm:ss")),
                    CsvValue(log.User?.username ?? log.Username ?? "System"),
                    CsvValue(log.Action ?? string.Empty)));
            }

            return File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv",
                $"AuditLogs_{DateTime.Now:yyyyMMddHHmmss}.csv");
        }

        public async Task<IActionResult> AuditLogsPdf(DateTime? startDate, DateTime? endDate)
        {
            var validation = DateFilterValidator.Validate(startDate, endDate, false, false);
            if (!validation.IsValid)
            {
                return BadRequest(validation.GetCombinedMessage());
            }

            var viewModel = new AuditLogReportViewModel
            {
                Logs = await BuildAuditLogQuery(startDate, endDate).ToListAsync(),
                StartDate = startDate,
                EndDate = endDate,
                GeneratedAt = DateTime.Now
            };

            return new ViewAsPdf("~/Views/Admin/AuditLogsPDF.cshtml", viewModel)
            {
                FileName = $"AuditLogs_{viewModel.GeneratedAt:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(20, 20, 40, 20),
                CustomSwitches = "--footer-center \"Page [page] of [topage]\" --footer-font-size \"10\" --footer-spacing 5 --footer-line"
            };
        }

        private IQueryable<AuditLog> BuildAuditLogQuery(DateTime? startDate, DateTime? endDate)
        {
            var query = _context.AuditLogs
                .Include(log => log.User)
                .AsQueryable();

            if (startDate.HasValue)
            {
                query = query.Where(log => log.DateTime >= startDate.Value.Date);
            }

            if (endDate.HasValue)
            {
                query = query.Where(log => log.DateTime < endDate.Value.Date.AddDays(1));
            }

            return query.OrderByDescending(log => log.DateTime);
        }

        private static string CsvValue(string value)
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateCreditCollectionStatus(int SaleID, string status, decimal? amount = null)
        {
            if (SaleID <= 0)
            {
                return BadRequest(new { success = false, message = "Invalid sale ID." });
            }

            if (status != "Paid" && status != "Partial")
            {
                return BadRequest(new { success = false, message = "Invalid status value." });
            }

            var userIdClaim = User.FindFirst("UserId")?.Value;
            if (!int.TryParse(userIdClaim, out var currentUserId))
            {
                return Forbid();
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var sale = await _context.Sales
                    .FromSqlRaw("SELECT * FROM `Sales` WHERE `SaleID` = {0} FOR UPDATE", SaleID)
                    .AsTracking()
                    .FirstOrDefaultAsync();

                if (sale == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new { success = false, message = "Sale not found." });
                }

                if (!string.Equals(sale.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase))
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new { success = false, message = "Only credit sales can be updated here." });
                }

                var isVoided = await _context.SaleReversals
                    .AsNoTracking()
                    .AnyAsync(r => r.OriginalSaleID == sale.SaleID);

                if (isVoided)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new { success = false, message = "Voided sales cannot be updated." });
                }

                var paidSoFar = await _context.CreditPayments
                    .AsNoTracking()
                    .Where(p => p.SaleID == sale.SaleID)
                    .SumAsync(p => (decimal?)p.Amount) ?? 0m;

                var hasPayments = await _context.CreditPayments
                    .AsNoTracking()
                    .AnyAsync(p => p.SaleID == sale.SaleID);

                var adjustmentsSoFar = await _context.CreditAdjustments
                    .AsNoTracking()
                    .Where(a => a.SaleID == sale.SaleID)
                    .SumAsync(a => (decimal?)a.AdjustmentAmount) ?? 0m;

                var hasAdjustments = await _context.CreditAdjustments
                    .AsNoTracking()
                    .AnyAsync(a => a.SaleID == sale.SaleID);

                var hasLedger = hasPayments || hasAdjustments;
                var previousBalance = CreditCollectionsController.CalculateOutstandingBalance(
                    sale, paidSoFar, adjustmentsSoFar, false, hasLedger);

                if (previousBalance <= 0m)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new { success = false, message = "This credit sale is already fully paid." });
                }

                decimal paymentAmount;
                if (status == "Paid")
                {
                    paymentAmount = previousBalance;
                }
                else
                {
                    if (!amount.HasValue || amount.Value <= 0m)
                    {
                        await transaction.RollbackAsync();
                        return BadRequest(new { success = false, message = "Please enter a valid payment amount greater than 0." });
                    }

                    paymentAmount = Math.Round(amount.Value, 2, MidpointRounding.AwayFromZero);
                    var minimumPartialPayment = Math.Min(
                        previousBalance,
                        Math.Max(0.01m, Math.Round(previousBalance * 0.20m, 2, MidpointRounding.AwayFromZero)));

                    if (paymentAmount < minimumPartialPayment)
                    {
                        await transaction.RollbackAsync();
                        return BadRequest(new
                        {
                            success = false,
                            message = $"Partial payment must be at least 20% of the remaining balance (minimum ₱{minimumPartialPayment:N2})."
                        });
                    }

                    if (paymentAmount > previousBalance)
                    {
                        await transaction.RollbackAsync();
                        return BadRequest(new
                        {
                            success = false,
                            message = $"Payment amount cannot exceed the remaining balance of {previousBalance:N2}."
                        });
                    }
                }

                var remainingBalance = Math.Round(previousBalance - paymentAmount, 2, MidpointRounding.AwayFromZero);
                if (remainingBalance < 0m)
                {
                    remainingBalance = 0m;
                }

                var previousStatus = sale.PaymentStatus;
                var newStatus = remainingBalance <= 0m ? "Paid" : "Partial";
                var paymentNotes = newStatus == "Paid" ? "Marked as Paid" : "Partial payment recorded";
                var now = DateTime.Now;
                var clientName = string.IsNullOrWhiteSpace(sale.ClientName)
                    ? "Unknown Client"
                    : sale.ClientName.Trim();
                if (clientName.Length > 100)
                {
                    clientName = clientName.Substring(0, 100);
                }

                _context.CreditPayments.Add(new CreditPayment
                {
                    SaleID = sale.SaleID,
                    ClientName = clientName,
                    Amount = paymentAmount,
                    PaymentMethod = "Cash",
                    PreviousBalance = previousBalance,
                    RemainingBalance = remainingBalance,
                    RecordedByUserId = currentUserId,
                    PaymentDate = now,
                    Notes = paymentNotes
                });

                sale.PaymentStatus = newStatus;

                var auditAction = $"Recorded payment of {paymentAmount:N2} for credit sale #{sale.SaleID} (balance {previousBalance:N2} -> {remainingBalance:N2}, status: {newStatus}).";

                _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                    actor: User,
                    action: auditAction,
                    entityType: "CreditPayment",
                    entityId: sale.SaleID.ToString(),
                    reason: paymentNotes,
                    beforeValues: new
                    {
                        Balance = previousBalance,
                        PaymentStatus = previousStatus
                    },
                    afterValues: new
                    {
                        PaymentAmount = paymentAmount,
                        RemainingBalance = remainingBalance,
                        PaymentStatus = newStatus,
                        ClientName = clientName
                    },
                    timestamp: now,
                    explicitUserId: currentUserId));

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                var updatedTotalCreditSales = GetTotalCreditSalesAmount();

                return Json(new
                {
                    success = true,
                    message = $"Payment of {paymentAmount:N2} recorded. Status updated to {newStatus} (Remaining balance: {remainingBalance:N2}).",
                    totalCreditSales = updatedTotalCreditSales,
                    formattedTotalCreditSales = updatedTotalCreditSales.ToString("N2")
                });
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = "An error occurred while updating the payment status."
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VoidSale([FromBody] VoidSaleRequest? request)
        {
            if (request == null || request.SaleId <= 0)
            {
                return BadRequest(new { success = false, message = "Invalid sale void request." });
            }

            var userIdClaim = User.FindFirst("UserId")?.Value;
            if (!int.TryParse(userIdClaim, out var currentUserId))
            {
                return Forbid();
            }

            var trimmedReason = request.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedReason) || trimmedReason.Length < 3)
            {
                return BadRequest(new { success = false, message = "A void reason of at least 3 characters is required." });
            }

            if (trimmedReason.Length > 255)
            {
                return BadRequest(new { success = false, message = "Void reason cannot exceed 255 characters." });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Lock the sale row so concurrent void/payment requests serialize cleanly
                var sale = await _context.Sales
                    .FromSqlRaw("SELECT * FROM `Sales` WHERE `SaleID` = {0} FOR UPDATE", request.SaleId)
                    .AsTracking()
                    .FirstOrDefaultAsync();

                if (sale == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new { success = false, message = "Sale not found." });
                }

                var alreadyVoided = await _context.SaleReversals
                    .AsNoTracking()
                    .AnyAsync(r => r.OriginalSaleID == sale.SaleID);

                if (alreadyVoided)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new { success = false, message = $"Sale #{sale.SaleID} has already been voided." });
                }

                var now = DateTime.Now;

                // Close any pending cancellation requests on this sale when voided directly by Admin
                var pendingRequests = await _context.SaleCancellationRequests
                    .Where(r => r.SaleID == sale.SaleID && r.Status == "Pending")
                    .ToListAsync();

                foreach (var pending in pendingRequests)
                {
                    pending.Status = "Approved";
                    pending.ReviewedByUserId = currentUserId;
                    pending.ReviewedAt = now;
                    pending.ReviewNotes = "Approved via direct Admin void";
                }

                sale.ApprovalStatus = "Voided";
                sale.ApprovedByUserId = currentUserId;
                sale.ApprovedAt = now;

                // Preserve original sale and details; create linked reversal record
                var reversal = new SaleReversal
                {
                    OriginalSaleID = sale.SaleID,
                    ReversedAmount = sale.TotalAmount,
                    Reason = trimmedReason,
                    ApprovedByUserId = currentUserId,
                    ReversedAt = now
                };
                _context.SaleReversals.Add(reversal);

                // Restore retail inventory quantities in ascending ItemID order with audit trail
                var retailDetails = await _context.SalesDetails
                    .AsNoTracking()
                    .Where(sd => sd.SaleID == sale.SaleID && sd.ItemID.HasValue)
                    .OrderBy(sd => sd.ItemID)
                    .ToListAsync();

                var distinctItemIds = retailDetails
                    .Select(sd => sd.ItemID!.Value)
                    .Distinct()
                    .OrderBy(id => id)
                    .ToList();

                var lockedInventory = new Dictionary<int, Inventory>(distinctItemIds.Count);
                foreach (var itemId in distinctItemIds)
                {
                    var lockedItem = await _context.Inventory
                        .FromSqlRaw("SELECT * FROM `Inventory` WHERE `ItemID` = {0} FOR UPDATE", itemId)
                        .AsTracking()
                        .FirstOrDefaultAsync();

                    if (lockedItem != null)
                    {
                        lockedInventory[itemId] = lockedItem;
                    }
                }

                var restoredItems = new List<object>();
                foreach (var detail in retailDetails)
                {
                    if (lockedInventory.TryGetValue(detail.ItemID!.Value, out var inventoryItem))
                    {
                        var previousQty = inventoryItem.Quantity;
                        inventoryItem.Quantity += detail.Quantity;
                        var newQty = inventoryItem.Quantity;
                        inventoryItem.Status = inventoryItem.Quantity <= inventoryItem.ReorderLevel ? "Low Stock" : "Active";

                        var displayName = PaperVariantCatalog.FormatDisplayName(inventoryItem);
                        var movementItemName = displayName.Length <= 100 ? displayName : displayName.Substring(0, 100);
                        var movementReason = $"Stock restored from voided Sale #{sale.SaleID}: {trimmedReason}";
                        if (movementReason.Length > 255)
                        {
                            movementReason = movementReason.Substring(0, 255);
                        }

                        restoredItems.Add(new
                        {
                            inventoryItem.ItemID,
                            ItemName = displayName,
                            Variant = PaperVariantCatalog.FormatVariantSummary(inventoryItem),
                            PreviousQuantity = previousQty,
                            NewQuantity = newQty
                        });

                        _context.StockMovements.Add(new StockMovement
                        {
                            ItemID = inventoryItem.ItemID,
                            ItemName = movementItemName,
                            UserId = currentUserId,
                            SaleID = sale.SaleID,
                            ChangeType = "VoidReversal",
                            PreviousQuantity = previousQty,
                            NewQuantity = newQty,
                            QuantityChange = newQty - previousQty,
                            Reason = movementReason,
                            CreatedAt = now
                        });
                    }
                }

                await _context.SaveChangesAsync();

                var auditAction = $"Voided sale #{sale.SaleID} ({sale.TotalAmount:N2}). Reversal #{reversal.SaleReversalID}. Reason: {trimmedReason}";

                _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                    actor: User,
                    action: auditAction,
                    entityType: "SaleReversal",
                    entityId: sale.SaleID.ToString(),
                    reason: trimmedReason,
                    beforeValues: new
                    {
                        sale.TotalAmount,
                        sale.PaymentMethod,
                        sale.PaymentStatus,
                        Voided = false
                    },
                    afterValues: new
                    {
                        ReversalId = reversal.SaleReversalID,
                        ReversedAmount = sale.TotalAmount,
                        Voided = true,
                        RestoredRetailLines = retailDetails.Count,
                        RestoredItems = restoredItems
                    },
                    timestamp: now,
                    explicitUserId: currentUserId));

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Json(new
                {
                    success = true,
                    message = $"Sale #{sale.SaleID} has been voided (Reversal #{reversal.SaleReversalID}). Original transaction preserved.",
                    reversalId = reversal.SaleReversalID
                });
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                return Conflict(new { success = false, message = "This sale has already been voided or could not be reversed." });
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = "An error occurred while voiding the sale."
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveSale([FromBody] ApproveSaleRequest? request)
        {
            if (request == null || request.SaleId <= 0)
            {
                return BadRequest(new { success = false, message = "Invalid sale approval request." });
            }

            var userIdClaim = User.FindFirst("UserId")?.Value;
            if (!int.TryParse(userIdClaim, out var currentUserId))
            {
                return Forbid();
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var sale = await _context.Sales
                    .FromSqlRaw("SELECT * FROM `Sales` WHERE `SaleID` = {0} FOR UPDATE", request.SaleId)
                    .AsTracking()
                    .FirstOrDefaultAsync();

                if (sale == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new { success = false, message = "Sale not found." });
                }

                var isVoided = await _context.SaleReversals
                    .AsNoTracking()
                    .AnyAsync(r => r.OriginalSaleID == sale.SaleID);

                if (isVoided || string.Equals(sale.ApprovalStatus, "Voided", StringComparison.OrdinalIgnoreCase))
                {
                    await transaction.RollbackAsync();
                    return Conflict(new { success = false, message = $"Sale #{sale.SaleID} has already been voided/cancelled." });
                }

                if (string.Equals(sale.ApprovalStatus, "Approved", StringComparison.OrdinalIgnoreCase))
                {
                    await transaction.RollbackAsync();
                    return Conflict(new { success = false, message = $"Sale #{sale.SaleID} has already been approved." });
                }

                var hasPendingCancellation = await _context.SaleCancellationRequests
                    .AsNoTracking()
                    .AnyAsync(r => r.SaleID == sale.SaleID && r.Status == "Pending");

                if (hasPendingCancellation)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new { success = false, message = $"Sale #{sale.SaleID} has a pending cancellation request. Please approve or reject that request first." });
                }

                var previousApprovalStatus = sale.ApprovalStatus;
                var previousPaymentStatus = sale.PaymentStatus;
                var now = DateTime.Now;
                sale.ApprovalStatus = "Approved";
                sale.ApprovedByUserId = currentUserId;
                sale.ApprovedAt = now;

                if (!string.Equals(sale.PaymentMethod, "Credit", StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(sale.PaymentStatus) ||
                     string.Equals(sale.PaymentStatus, "Pending", StringComparison.OrdinalIgnoreCase)))
                {
                    sale.PaymentStatus = "Paid";
                }

                _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                    actor: User,
                    action: $"Approved sale #{sale.SaleID} ({sale.TotalAmount:N2}, {sale.PaymentMethod}).",
                    entityType: "Sale",
                    entityId: sale.SaleID.ToString(),
                    beforeValues: new
                    {
                        ApprovalStatus = previousApprovalStatus,
                        PaymentStatus = previousPaymentStatus
                    },
                    afterValues: new
                    {
                        ApprovalStatus = "Approved",
                        ApprovedByUserId = currentUserId,
                        ApprovedAt = now,
                        sale.PaymentStatus
                    },
                    timestamp: now,
                    explicitUserId: currentUserId));

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Json(new
                {
                    success = true,
                    message = $"Sale #{sale.SaleID} has been approved."
                });
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = "An error occurred while approving the sale."
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReviewCancellationRequest([FromBody] ReviewCancellationRequestDto? request)
        {
            if (request == null || request.RequestId <= 0)
            {
                return BadRequest(new { success = false, message = "Invalid cancellation review request." });
            }

            var decision = request.Decision?.Trim();
            if (!string.Equals(decision, "Approve", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(decision, "Reject", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { success = false, message = "Decision must be either Approve or Reject." });
            }

            var userIdClaim = User.FindFirst("UserId")?.Value;
            if (!int.TryParse(userIdClaim, out var currentUserId))
            {
                return Forbid();
            }

            var trimmedNotes = request.ReviewNotes?.Trim();
            if (!string.IsNullOrEmpty(trimmedNotes) && trimmedNotes.Length > 255)
            {
                return BadRequest(new { success = false, message = "Review notes cannot exceed 255 characters." });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var cancellationRequest = await _context.SaleCancellationRequests
                    .FromSqlRaw("SELECT * FROM `SaleCancellationRequests` WHERE `SaleCancellationRequestID` = {0} FOR UPDATE", request.RequestId)
                    .AsTracking()
                    .FirstOrDefaultAsync();

                if (cancellationRequest == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new { success = false, message = "Cancellation request not found." });
                }

                // Lock the parent sale row to prevent race conditions with payments or concurrent reviews
                var sale = await _context.Sales
                    .FromSqlRaw("SELECT * FROM `Sales` WHERE `SaleID` = {0} FOR UPDATE", cancellationRequest.SaleID)
                    .AsTracking()
                    .FirstOrDefaultAsync();

                if (sale == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new { success = false, message = "Associated sale was not found." });
                }

                if (!string.Equals(cancellationRequest.Status, "Pending", StringComparison.OrdinalIgnoreCase))
                {
                    await transaction.RollbackAsync();
                    return Conflict(new { success = false, message = $"Cancellation request #{cancellationRequest.SaleCancellationRequestID} has already been {cancellationRequest.Status.ToLowerInvariant()}." });
                }

                var requestingUser = await _context.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == cancellationRequest.RequestedByUserId);
                var requestingUsername = requestingUser?.username ?? $"User #{cancellationRequest.RequestedByUserId}";

                var now = DateTime.Now;

                if (string.Equals(decision, "Reject", StringComparison.OrdinalIgnoreCase))
                {
                    cancellationRequest.Status = "Rejected";
                    cancellationRequest.ReviewedByUserId = currentUserId;
                    cancellationRequest.ReviewedAt = now;
                    cancellationRequest.ReviewNotes = string.IsNullOrWhiteSpace(trimmedNotes) ? null : trimmedNotes;

                    var rejectAction = $"Rejected cancellation request #{cancellationRequest.SaleCancellationRequestID} for sale #{sale.SaleID} (requested by {requestingUsername}).";
                    _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                        actor: User,
                        action: rejectAction,
                        entityType: "SaleCancellationRequest",
                        entityId: sale.SaleID.ToString(),
                        reason: trimmedNotes ?? cancellationRequest.Reason,
                        beforeValues: new
                        {
                            RequestId = cancellationRequest.SaleCancellationRequestID,
                            RequestStatus = "Pending"
                        },
                        afterValues: new
                        {
                            RequestId = cancellationRequest.SaleCancellationRequestID,
                            RequestStatus = "Rejected",
                            RequestedByUserId = cancellationRequest.RequestedByUserId,
                            RequestedBy = requestingUsername,
                            cancellationRequest.RequestedAt,
                            ReviewedByUserId = currentUserId,
                            ReviewedAt = now,
                            ReviewNotes = cancellationRequest.ReviewNotes
                        },
                        timestamp: now,
                        explicitUserId: currentUserId));

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    return Json(new
                    {
                        success = true,
                        message = $"Cancellation request for Sale #{sale.SaleID} has been rejected."
                    });
                }

                // Approve path: verify not already voided, create SaleReversal, restore retail stock, preserve original sale
                var alreadyVoided = await _context.SaleReversals
                    .AsNoTracking()
                    .AnyAsync(r => r.OriginalSaleID == sale.SaleID);

                if (alreadyVoided)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new { success = false, message = $"Sale #{sale.SaleID} has already been voided/cancelled." });
                }

                cancellationRequest.Status = "Approved";
                cancellationRequest.ReviewedByUserId = currentUserId;
                cancellationRequest.ReviewedAt = now;
                cancellationRequest.ReviewNotes = string.IsNullOrWhiteSpace(trimmedNotes) ? null : trimmedNotes;

                sale.ApprovalStatus = "Voided";
                sale.ApprovedByUserId = currentUserId;
                sale.ApprovedAt = now;

                var reversal = new SaleReversal
                {
                    OriginalSaleID = sale.SaleID,
                    ReversedAmount = sale.TotalAmount,
                    Reason = cancellationRequest.Reason,
                    ApprovedByUserId = currentUserId,
                    ReversedAt = now
                };
                _context.SaleReversals.Add(reversal);

                // Restore retail inventory quantities in ascending ItemID order with audit trail
                var retailDetails = await _context.SalesDetails
                    .AsNoTracking()
                    .Where(sd => sd.SaleID == sale.SaleID && sd.ItemID.HasValue)
                    .OrderBy(sd => sd.ItemID)
                    .ToListAsync();

                var distinctItemIds = retailDetails
                    .Select(sd => sd.ItemID!.Value)
                    .Distinct()
                    .OrderBy(id => id)
                    .ToList();

                var lockedInventory = new Dictionary<int, Inventory>(distinctItemIds.Count);
                foreach (var itemId in distinctItemIds)
                {
                    var lockedItem = await _context.Inventory
                        .FromSqlRaw("SELECT * FROM `Inventory` WHERE `ItemID` = {0} FOR UPDATE", itemId)
                        .AsTracking()
                        .FirstOrDefaultAsync();

                    if (lockedItem != null)
                    {
                        lockedInventory[itemId] = lockedItem;
                    }
                }

                var restoredItems = new List<object>();
                foreach (var detail in retailDetails)
                {
                    if (lockedInventory.TryGetValue(detail.ItemID!.Value, out var inventoryItem))
                    {
                        var previousQty = inventoryItem.Quantity;
                        inventoryItem.Quantity += detail.Quantity;
                        var newQty = inventoryItem.Quantity;
                        inventoryItem.Status = inventoryItem.Quantity <= inventoryItem.ReorderLevel ? "Low Stock" : "Active";

                        var displayName = PaperVariantCatalog.FormatDisplayName(inventoryItem);
                        var movementItemName = displayName.Length <= 100 ? displayName : displayName.Substring(0, 100);
                        var movementReason = $"Stock restored from approved cancellation of Sale #{sale.SaleID}: {cancellationRequest.Reason}";
                        if (movementReason.Length > 255)
                        {
                            movementReason = movementReason.Substring(0, 255);
                        }

                        restoredItems.Add(new
                        {
                            inventoryItem.ItemID,
                            ItemName = displayName,
                            Variant = PaperVariantCatalog.FormatVariantSummary(inventoryItem),
                            PreviousQuantity = previousQty,
                            NewQuantity = newQty
                        });

                        _context.StockMovements.Add(new StockMovement
                        {
                            ItemID = inventoryItem.ItemID,
                            ItemName = movementItemName,
                            UserId = currentUserId,
                            SaleID = sale.SaleID,
                            ChangeType = "VoidReversal",
                            PreviousQuantity = previousQty,
                            NewQuantity = newQty,
                            QuantityChange = newQty - previousQty,
                            Reason = movementReason,
                            CreatedAt = now
                        });
                    }
                }

                await _context.SaveChangesAsync();

                var approveAction = $"Approved cancellation request #{cancellationRequest.SaleCancellationRequestID} and voided sale #{sale.SaleID} ({sale.TotalAmount:N2}), requested by {requestingUsername}. Reason: {cancellationRequest.Reason}";
                _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                    actor: User,
                    action: approveAction,
                    entityType: "SaleReversal",
                    entityId: sale.SaleID.ToString(),
                    reason: cancellationRequest.Reason,
                    beforeValues: new
                    {
                        sale.TotalAmount,
                        sale.PaymentMethod,
                        sale.PaymentStatus,
                        Voided = false,
                        RequestStatus = "Pending"
                    },
                    afterValues: new
                    {
                        RequestId = cancellationRequest.SaleCancellationRequestID,
                        RequestStatus = "Approved",
                        RequestedByUserId = cancellationRequest.RequestedByUserId,
                        RequestedBy = requestingUsername,
                        cancellationRequest.RequestedAt,
                        ApprovedByUserId = currentUserId,
                        ApprovedAt = now,
                        ReviewNotes = cancellationRequest.ReviewNotes,
                        ReversalId = reversal.SaleReversalID,
                        ReversedAmount = sale.TotalAmount,
                        Voided = true,
                        RestoredRetailLines = retailDetails.Count,
                        RestoredItems = restoredItems
                    },
                    timestamp: now,
                    explicitUserId: currentUserId));

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Json(new
                {
                    success = true,
                    message = $"Cancellation request approved. Sale #{sale.SaleID} has been marked as voided/cancelled.",
                    reversalId = reversal.SaleReversalID
                });
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                return Conflict(new { success = false, message = "This cancellation request has already been processed or could not be completed." });
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    success = false,
                    message = "An error occurred while reviewing the cancellation request."
                });
            }
        }

        private void AddAuditLog(
            string action,
            string entityType = "System",
            string? entityId = null,
            string? reason = null,
            object? beforeValues = null,
            object? afterValues = null)
        {
            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: User,
                action: action,
                entityType: entityType,
                entityId: entityId,
                reason: reason,
                beforeValues: beforeValues,
                afterValues: afterValues));
        }


        [HttpGet]
        public async Task<IActionResult> ExportSalesToExcel(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var validation = DateFilterValidator.Validate(
                startDate,
                endDate,
                hasOtherFilterSelected: !string.IsNullOrWhiteSpace(paymentMethod),
                requireAtLeastOneFilter: false);

            if (!validation.IsValid)
            {
                return BadRequest(validation.GetCombinedMessage());
            }

            var querySales = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .Include(s => s.ProcessedByUser)
                .Include(s => s.ApprovedByUser)
                .Include(s => s.Reversal)
                    .ThenInclude(r => r!.ApprovedByUser)
                .Include(s => s.CreditPayments)
                .Include(s => s.CreditAdjustments)
                .Include(s => s.CancellationRequests)
                    .ThenInclude(r => r.RequestedByUser)
                .Include(s => s.CancellationRequests)
                    .ThenInclude(r => r.ReviewedByUser)
                .AsQueryable();

            // Apply date filtering
            if (startDate.HasValue)
            {
                querySales = querySales.Where(s => s.TransactionDate >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                querySales = querySales.Where(s => s.TransactionDate <= endOfDay);
            }
            if (!string.IsNullOrEmpty(paymentMethod))
            {
                querySales = querySales.Where(s => s.PaymentMethod == paymentMethod);
            }

            var sales = await querySales
                .Where(s => s.Reversal == null && (s.ApprovalStatus == null || s.ApprovalStatus != "Voided"))
                .OrderByDescending(s => s.TransactionDate)
                .ToListAsync();

            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("Sales");
                worksheet.Cell(1, 1).Value = "Sale ID";
                worksheet.Cell(1, 2).Value = "Transaction Date";
                worksheet.Cell(1, 3).Value = "Total Amount";
                worksheet.Cell(1, 4).Value = "Processed By";
                worksheet.Cell(1, 5).Value = "Payment Method";
                worksheet.Cell(1, 6).Value = "Payment Status";
                worksheet.Cell(1, 7).Value = "Client Name";

                int row = 2;
                foreach (var sale in sales)
                {
                    worksheet.Cell(row, 1).Value = sale.SaleID;
                    worksheet.Cell(row, 2).Value = sale.TransactionDate.ToString("yyyy-MM-dd HH:mm:ss");
                    worksheet.Cell(row, 3).Value = sale.TotalAmount;
                    worksheet.Cell(row, 4).Value = sale.ProcessedByUser?.username ?? "N/A";
                    worksheet.Cell(row, 5).Value = sale.PaymentMethod;
                    worksheet.Cell(row, 6).Value = sale.Reversal != null ? $"Voided ({sale.PaymentStatus})" : sale.PaymentStatus;
                    worksheet.Cell(row, 7).Value = sale.ClientName ?? "N/A";
                    row++;
                }

                worksheet.Columns().AdjustToContents();

                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    var contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                    var fileName = $"Sales_{DateTime.Now:yyyyMMddHHmmss}.xlsx";
                    return File(stream.ToArray(), contentType, fileName);
                }
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportSalesToCsv(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var validation = DateFilterValidator.Validate(
                startDate,
                endDate,
                hasOtherFilterSelected: !string.IsNullOrWhiteSpace(paymentMethod),
                requireAtLeastOneFilter: false);

            if (!validation.IsValid)
            {
                return BadRequest(validation.GetCombinedMessage());
            }

            var querySales = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .Include(s => s.ProcessedByUser)
                .Include(s => s.ApprovedByUser)
                .Include(s => s.Reversal)
                    .ThenInclude(r => r!.ApprovedByUser)
                .Include(s => s.CreditPayments)
                .Include(s => s.CreditAdjustments)
                .Include(s => s.CancellationRequests)
                    .ThenInclude(r => r.RequestedByUser)
                .Include(s => s.CancellationRequests)
                    .ThenInclude(r => r.ReviewedByUser)
                .AsQueryable();

            // Apply date filtering
            if (startDate.HasValue)
            {
                querySales = querySales.Where(s => s.TransactionDate >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                querySales = querySales.Where(s => s.TransactionDate <= endOfDay);
            }

            // Apply payment method filtering
            if (!string.IsNullOrEmpty(paymentMethod))
            {
                querySales = querySales.Where(s => s.PaymentMethod == paymentMethod);
            }

            var sales = await querySales
                .Where(s => s.Reversal == null && (s.ApprovalStatus == null || s.ApprovalStatus != "Voided"))
                .OrderByDescending(s => s.TransactionDate)
                .ToListAsync();

            var csv = new StringBuilder();
            csv.AppendLine("Sale ID,Transaction Date,Total Amount,Processed By,Payment Method,Payment Status,Client Name");

            foreach (var sale in sales)
            {
                var displayStatus = sale.Reversal != null ? $"Voided ({sale.PaymentStatus})" : sale.PaymentStatus;
                csv.AppendLine($"\"{sale.SaleID}\",\"{sale.TransactionDate:yyyy-MM-dd HH:mm:ss}\",\"{sale.TotalAmount}\",\"{sale.ProcessedByUser?.username ?? "N/A"}\",\"{sale.PaymentMethod}\",\"{displayStatus}\",\"{sale.ClientName ?? "N/A"}\"");
            }

            var contentType = "text/csv";
            var fileName = $"Sales_{DateTime.Now:yyyyMMddHHmmss}.csv";
            return File(Encoding.UTF8.GetBytes(csv.ToString()), contentType, fileName);
        }


        //GET: Admin/CreateUser
        public IActionResult CreateUser()
        {
            return View("~/Views/Admin/User_Management/CreateUser.cshtml");

        }

        //POST: Admin/CreateUser
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreateUser(User user)
        {
            user.username = user.username?.Trim() ?? string.Empty;
            user.user_email = user.user_email?.Trim() ?? string.Empty;
            ModelState.Remove(nameof(user.password));
            ValidateUser(user, null, true);

            if (ModelState.IsValid)
            {
                using var transaction = _context.Database.BeginTransaction();
                try
                {
                    user.password = BCrypt.Net.BCrypt.HashPassword(user.password);
                    user.MustChangePassword = true;
                    _context.Users.Add(user);
                    _context.SaveChanges();

                    AddAuditLog(
                        action: $"Created user account \"{user.username}\" (ID {user.Id}, role: {user.user_role}).",
                        entityType: "User",
                        entityId: user.Id.ToString(),
                        afterValues: new
                        {
                            user.username,
                            user.user_email,
                            user.user_role,
                            user.IsActive,
                            user.MustChangePassword
                        });

                    _context.SaveChanges();
                    transaction.Commit();
                    return RedirectToAction(nameof(User_Management));
                }
                catch
                {
                    transaction.Rollback();
                    ModelState.AddModelError(string.Empty, "An error occurred while creating the user.");
                }
            }
            return View("~/Views/Admin/User_Management/CreateUser.cshtml", user);
        }
        //GET: Admin/EditUser
        [HttpGet]
        public IActionResult EditUser(int id)
        {
            var user = _context.Users.Find(id);

            if (user == null || user.IsDeleted)
            {
                return NotFound();
            }
            return View("~/Views/Admin/User_Management/EditUser.cshtml", user);
        }

        //POST: Admin/EditUser
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EditUser(User updateUser)
        {
            updateUser.username = updateUser.username?.Trim() ?? string.Empty;
            updateUser.user_email = updateUser.user_email?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(updateUser.password))
            {
                ModelState.Remove(nameof(PrintTrack.Models.User.password));
            }
            var existingUser = _context.Users.Find(updateUser.Id);

            if (existingUser == null || existingUser.IsDeleted)
            {
                return NotFound();
            }

            ValidateUser(updateUser, updateUser.Id, false);
            if (!ModelState.IsValid)
            {
                return View("~/Views/Admin/User_Management/EditUser.cshtml", updateUser);
            }

            var beforeValues = new
            {
                existingUser.username,
                existingUser.user_email,
                existingUser.user_role,
                existingUser.IsActive
            };

            using var transaction = _context.Database.BeginTransaction();
            try
            {
                existingUser.username = updateUser.username;
                existingUser.user_email = updateUser.user_email;
                existingUser.user_role = updateUser.user_role;

                // Only update password when a new password is provided
                var passwordUpdated = !string.IsNullOrWhiteSpace(updateUser.password);
                if (passwordUpdated)
                {
                    existingUser.password = BCrypt.Net.BCrypt.HashPassword(updateUser.password);
                }

                AddAuditLog(
                    action: $"Updated user account \"{existingUser.username}\" (ID {existingUser.Id}).",
                    entityType: "User",
                    entityId: existingUser.Id.ToString(),
                    beforeValues: beforeValues,
                    afterValues: new
                    {
                        existingUser.username,
                        existingUser.user_email,
                        existingUser.user_role,
                        existingUser.IsActive,
                        PasswordChanged = passwordUpdated
                    });

                _context.SaveChanges();
                transaction.Commit();

                return RedirectToAction(nameof(User_Management));

            }

            catch
            {
                transaction.Rollback();
                ModelState.AddModelError(string.Empty, "An error occurred while updating the user.");
                return View("~/Views/Admin/User_Management/EditUser.cshtml", updateUser);
            }
         
        }

        private void ValidateUser(User user, int? excludedUserId, bool passwordRequired)
        {
            if (string.IsNullOrWhiteSpace(user.username) || user.username.Trim().Length < 3)
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.username), "Username must be at least 3 characters.");
            }
            else if (user.username.Trim().Length > 50)
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.username), "Username must not exceed 50 characters.");
            }

            if (string.IsNullOrWhiteSpace(user.user_email))
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.user_email), "Email is required.");
            }
            else
            {
                try
                {
                    _ = new MailAddress(user.user_email.Trim());
                }
                catch (FormatException)
                {
                    ModelState.AddModelError(nameof(PrintTrack.Models.User.user_email), "Enter a valid email address.");
                }
            }

            if (string.IsNullOrWhiteSpace(user.user_role) ||
                (user.user_role != "Admin" && user.user_role != "Staff"))
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.user_role), "Select a valid role.");
            }

            var normalizedUsername = user.username?.Trim();
            var normalizedEmail = user.user_email?.Trim();
            if (_context.Users.Any(existing =>
                    !existing.IsDeleted &&
                    existing.Id != excludedUserId &&
                    (existing.username.ToUpper() == normalizedUsername!.ToUpper() ||
                     existing.user_email.ToUpper() == normalizedEmail!.ToUpper())))
            {
                ModelState.AddModelError(string.Empty, "Username or email is already in use.");
            }

            if (passwordRequired && string.IsNullOrWhiteSpace(user.password))
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.password), "Password is required.");
            }

        }

        // POST: Admin/DeleteUser (Soft Delete — preserves all historical records processed by the user)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteUser(int id)
        {
            var user = _context.Users.Find(id);

            if (user == null || user.IsDeleted)
            {
                return NotFound();
            }

            // Prevent an admin from deleting their own account
            var currentUserIdClaim = User.FindFirst("UserId")?.Value;
            if (int.TryParse(currentUserIdClaim, out var currentUserId) && currentUserId == id)
            {
                TempData["ErrorMessage"] = "You cannot delete your own account.";
                return RedirectToAction(nameof(User_Management));
            }

            // Prevent deleting the last active Admin account
            if (user.user_role == "Admin" && user.IsActive)
            {
                var activeAdminCount = _context.Users
                    .Count(u => u.user_role == "Admin" && u.IsActive && !u.IsDeleted);

                if (activeAdminCount <= 1)
                {
                    TempData["ErrorMessage"] = "Cannot delete the last active Admin account.";
                    return RedirectToAction(nameof(User_Management));
                }
            }

            var deletedUserId = user.Id;
            var deletedUsername = user.username;
            var nowUtc = DateTime.UtcNow;
            var beforeValues = new
            {
                user.Id,
                user.username,
                user.user_email,
                user.user_role,
                user.IsActive,
                user.IsDeleted
            };

            using var transaction = _context.Database.BeginTransaction();
            try
            {
                user.IsDeleted = true;
                user.IsActive = false;
                user.DeletedAt = nowUtc;
                user.passwordResetToken = null;
                user.passwordResetTokenExpiration = null;

                var activeDevices = _context.TrustedDevices
                    .Where(td => td.UserId == user.Id && td.RevokedAtUtc == null)
                    .ToList();
                foreach (var device in activeDevices)
                {
                    device.RevokedAtUtc = nowUtc;
                }

                AddAuditLog(
                    action: $"Deleted user account \"{deletedUsername}\" (ID {deletedUserId}).",
                    entityType: "User",
                    entityId: deletedUserId.ToString(),
                    beforeValues: beforeValues,
                    afterValues: new { IsDeleted = true, IsActive = false, DeletedAt = nowUtc });

                _context.SaveChanges();
                transaction.Commit();

                TempData["SuccessMessage"] = $"User \"{deletedUsername}\" has been deleted. All historical records processed by this user remain intact.";
            }
            catch (DbUpdateException)
            {
                transaction.Rollback();
                TempData["ErrorMessage"] = "Unable to delete this user. Please try again.";
            }

            return RedirectToAction(nameof(User_Management));
        }

        // POST: Admin/ToggleUserActive
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ToggleUserActive(int id)
        {
            var user = _context.Users.Find(id);
            if (user == null || user.IsDeleted)
            {
                return NotFound();
            }

            // Prevent an admin from deactivating their own account
            var currentUserIdClaim = User.FindFirst("UserId")?.Value;
            if (int.TryParse(currentUserIdClaim, out var currentUserId) && currentUserId == id)
            {
                TempData["ErrorMessage"] = "You cannot deactivate your own account.";
                return RedirectToAction(nameof(User_Management));
            }

            // Prevent deactivating the last active Admin account
            if (user.user_role == "Admin" && user.IsActive)
            {
                var activeAdminCount = _context.Users
                    .Count(u => u.user_role == "Admin" && u.IsActive && !u.IsDeleted);

                if (activeAdminCount <= 1)
                {
                    TempData["ErrorMessage"] = "Cannot deactivate the last active Admin account.";
                    return RedirectToAction(nameof(User_Management));
                }
            }

            var previousActiveStatus = user.IsActive;
            using var transaction = _context.Database.BeginTransaction();
            try
            {
                user.IsActive = !user.IsActive;

                if (!user.IsActive)
                {
                    var nowUtc = DateTime.UtcNow;
                    var activeDevices = _context.TrustedDevices
                        .Where(td => td.UserId == user.Id && td.RevokedAtUtc == null)
                        .ToList();
                    foreach (var device in activeDevices)
                    {
                        device.RevokedAtUtc = nowUtc;
                    }
                }

                AddAuditLog(
                    action: $"User \"{user.username}\" (ID {user.Id}) was {(user.IsActive ? "activated" : "deactivated")}.",
                    entityType: "User",
                    entityId: user.Id.ToString(),
                    beforeValues: new { IsActive = previousActiveStatus },
                    afterValues: new { IsActive = user.IsActive });

                _context.SaveChanges();
                transaction.Commit();

                TempData["SuccessMessage"] = $"Account \"{user.username}\" has been {(user.IsActive ? "activated" : "deactivated")}.";
            }
            catch
            {
                transaction.Rollback();
                TempData["ErrorMessage"] = "Unable to update account status. Please try again.";
            }

            return RedirectToAction(nameof(User_Management));
        }

        [HttpPost]
        public async Task<IActionResult> BackupDatabase()
        {
            try
            {
                var backupService = HttpContext.RequestServices.GetRequiredService<IDatabaseBackupService>();
                var result = await backupService.BackupDatabaseAsync();

                if (result.Success)
                {
                    AddAuditLog(
                        action: $"Manual database backup completed successfully. File: {result.File}",
                        entityType: "Backup",
                        entityId: result.File,
                        afterValues: new
                        {
                            result.File,
                            result.BlobName,
                            result.Sha256,
                            result.Verified,
                            result.DeletedExpiredRemote,
                            result.DeletedExpiredLocal
                        });
                    await _context.SaveChangesAsync();
                    return Json(new { success = true, message = $"Database backed up successfully: {result.File}", timestamp = result.Timestamp });
                }
                else
                {
                    return Json(new { success = false, message = $"Backup failed: {result.Error}" });
                }
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = $"Error during backup: {ex.Message}" });
            }
        }
    }

    public class ApproveSaleRequest
    {
        public int SaleId { get; set; }
    }

    public class VoidSaleRequest
    {
        public int SaleId { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    public class ReviewCancellationRequestDto
    {
        public int RequestId { get; set; }
        public string Decision { get; set; } = string.Empty;
        public string? ReviewNotes { get; set; }
    }
}