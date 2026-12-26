using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using PrintTrack.Data;
using PrintTrack.Models;
using PrintTrack.Services;
using Rotativa.AspNetCore;
using Rotativa.AspNetCore.Options;
using System.Text;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin,Owner")]
    public class AnalyticsController : Controller
    {
        private readonly ApplicationDBContext _context;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<AnalyticsController> _logger;
        private readonly IPythonApiClient _pythonApiClient;

        public AnalyticsController(ApplicationDBContext context, IHttpClientFactory httpClientFactory, ILogger<AnalyticsController> logger, IPythonApiClient pythonApiClient)
        {
            _context = context;
            _httpClientFactory = httpClientFactory;
            _logger = logger;
            _pythonApiClient = pythonApiClient;
        }

        public async Task<IActionResult> AnalyticDashboard(string period = "today", DateTime? startDate = null, DateTime? endDate = null)
        {
            try
            {
                var isCustom = string.Equals(period, "custom", StringComparison.OrdinalIgnoreCase);
                var validation = DateFilterValidator.Validate(
                    startDate,
                    endDate,
                    hasOtherFilterSelected: !isCustom && !string.IsNullOrWhiteSpace(period),
                    requireAtLeastOneFilter: false,
                    requireBothDates: isCustom);

                ViewBag.StartDateError = validation.StartDateError;
                ViewBag.EndDateError = validation.EndDateError;
                ViewBag.FilterGeneralError = validation.GeneralError;

                var (rangeStart, rangeEnd) = validation.IsValid
                    ? GetDateRange(period, startDate, endDate)
                    : GetDateRange("today", null, null);

                var kpiData = await CalculateKPIMetrics(rangeStart, rangeEnd);
                ViewBag.TotalSales = kpiData.TotalSales;
                ViewBag.PrintJobs = kpiData.PrintJobs;
                ViewBag.PagesUsed = kpiData.PagesUsed;
                ViewBag.Photocopies = kpiData.Photocopies;

                var salesTrend = await GetSalesTrend(rangeStart, rangeEnd);
                ViewBag.SalesTrendJson = JsonConvert.SerializeObject(salesTrend);
                ViewBag.SalesTrend = salesTrend;

                var serviceBreakdown = await GetServiceBreakdown(rangeStart, rangeEnd);
                ViewBag.ServiceBreakdownJson = JsonConvert.SerializeObject(serviceBreakdown);
                ViewBag.ServiceBreakdown = serviceBreakdown;

                var inventoryDistribution = await GetInventoryCategoriesDistribution();
                ViewBag.InventoryDistributionJson = JsonConvert.SerializeObject(inventoryDistribution);
                ViewBag.InventoryDistribution = inventoryDistribution;

                var paperConsumption = await GetPaperConsumption(rangeStart, rangeEnd);
                ViewBag.PaperConsumption = paperConsumption.Take(5).ToList();

                var lowStockItems = await GetLowStockItems();
                ViewBag.LowStockItems = lowStockItems.Take(10).ToList();

                var topProducts = await GetTopSellingProducts(rangeStart, rangeEnd);
                ViewBag.TopProducts = topProducts.Take(5).ToList();

                var topServices = await GetTopServices(rangeStart, rangeEnd);
                ViewBag.TopServices = topServices;

                var forecastData = await GetForecastDataAsync();
                ViewBag.ForecastData = forecastData;
                ViewBag.ForecastError = forecastData == null ? "Unable to retrieve forecast data" : null;

                ViewBag.SelectedPeriod = period;
                ViewBag.StartDate = startDate?.ToString("yyyy-MM-dd");
                ViewBag.EndDate = endDate?.ToString("yyyy-MM-dd");

                return View("~/Views/Admin/Analytics.cshtml");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading analytics dashboard");
                ViewBag.ErrorMessage = "Unable to load analytics data.";
                return View("~/Views/Admin/Analytics.cshtml");
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportAnalyticsToPDF(string period = "today", DateTime? startDate = null, DateTime? endDate = null)
        {
            try
            {
                var isCustom = string.Equals(period, "custom", StringComparison.OrdinalIgnoreCase);
                var validation = DateFilterValidator.Validate(
                    startDate,
                    endDate,
                    hasOtherFilterSelected: !isCustom && !string.IsNullOrWhiteSpace(period),
                    requireAtLeastOneFilter: false,
                    requireBothDates: isCustom);

                if (!validation.IsValid)
                {
                    return BadRequest(validation.GetCombinedMessage());
                }

                var (rangeStart, rangeEnd) = GetDateRange(period, startDate, endDate);
                int itemsPerPage = 10;

                var kpiData = await CalculateKPIMetrics(rangeStart, rangeEnd);
                ViewBag.TotalSales = kpiData.TotalSales;
                ViewBag.PrintJobs = kpiData.PrintJobs;
                ViewBag.PagesUsed = kpiData.PagesUsed;
                ViewBag.Photocopies = kpiData.Photocopies;

                // Get all data and paginate
                var allSalesTrend = await GetSalesTrend(rangeStart, rangeEnd);
                var salesTrendPages = PaginateData(allSalesTrend, itemsPerPage);
                ViewBag.SalesTrendPages = salesTrendPages;

                var serviceBreakdown = await GetServiceBreakdown(rangeStart, rangeEnd);
                ViewBag.ServiceBreakdown = serviceBreakdown;

                var inventoryDistribution = await GetInventoryCategoriesDistribution();
                ViewBag.InventoryDistribution = inventoryDistribution;

                var allPaperConsumption = await GetPaperConsumption(rangeStart, rangeEnd);
                var paperConsumptionPages = PaginateData(allPaperConsumption, itemsPerPage);
                ViewBag.PaperConsumptionPages = paperConsumptionPages;

                var allLowStockItems = await GetLowStockItems();
                var lowStockPages = PaginateData(allLowStockItems, itemsPerPage);
                ViewBag.LowStockItemsPages = lowStockPages;

                var allTopProducts = await GetTopSellingProducts(rangeStart, rangeEnd);
                var topProductsPages = PaginateData(allTopProducts, itemsPerPage);
                ViewBag.TopProductsPages = topProductsPages;

                var topServices = await GetTopServices(rangeStart, rangeEnd);
                ViewBag.TopServices = topServices;

                ViewBag.SelectedPeriod = period;
                ViewBag.StartDate = rangeStart.ToString("yyyy-MM-dd");
                ViewBag.EndDate = rangeEnd.AddDays(-1).ToString("yyyy-MM-dd");

                return new ViewAsPdf("~/Views/Admin/AnalyticsPDF.cshtml", ViewData)
                {
                    FileName = $"AnalyticsReport_{DateTime.Now:yyyyMMddHHmmss}.pdf",
                    PageSize = Size.A4,
                    PageOrientation = Orientation.Portrait,
                    PageMargins = new Margins(20, 20, 40, 20),
                    CustomSwitches = "--footer-center \"Page [page] of [topage]\" --footer-font-size \"10\" --footer-spacing 5 --footer-line"
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting analytics to PDF");
                return BadRequest("Unable to export analytics data to PDF.");
            }
        }

        private (DateTime, DateTime) GetDateRange(string period, DateTime? startDate, DateTime? endDate)
        {
            var today = DateTime.Now.Date;
            return period switch
            {
                "week" => (today.AddDays(-6), today.AddDays(1)),
                "month" => (today.AddMonths(-1), today.AddDays(1)),
                "quarter" => (today.AddMonths(-3), today.AddDays(1)),
                "year" => (today.AddYears(-1), today.AddDays(1)),
                "custom" when startDate.HasValue && endDate.HasValue =>
                    (startDate.Value.Date, endDate.Value.Date.AddDays(1)),
                _ => (today, today.AddDays(1))
            };
        }

        private async Task<dynamic> CalculateKPIMetrics(DateTime startDate, DateTime endDate)
        {
            var salesInRange = _context.Sales
                .Where(s => s.TransactionDate >= startDate && s.TransactionDate < endDate && !_context.SaleReversals.Any(r => r.OriginalSaleID == s.SaleID));

            var salesDetailsInRange = _context.SalesDetails
                .Where(sd => salesInRange.Any(s => s.SaleID == sd.SaleID));

            var salesForTotals = await _context.Sales
                .AsNoTracking()
                .Include(s => s.Reversal)
                .Include(s => s.CreditPayments)
                .Include(s => s.CreditAdjustments)
                .Where(s => s.TransactionDate >= startDate && s.TransactionDate < endDate)
                .ToListAsync();

            decimal totalSales = salesForTotals.Sum(s => CreditCollectionsController.GetRealizedSaleAmount(s));

            int printJobs = await salesDetailsInRange
                .Where(sd => sd.ServiceType == "Printing")
                .CountAsync();

            int pagesUsed = await salesDetailsInRange
                .Where(sd => sd.ServiceType == "Printing")
                .SumAsync(sd => sd.Quantity);

            int photocopies = await salesDetailsInRange
                .Where(sd => sd.ServiceType == "Photocopy")
                .CountAsync();

            return new { TotalSales = totalSales, PrintJobs = printJobs, PagesUsed = pagesUsed, Photocopies = photocopies };
        }


        private async Task<List<Dictionary<string, object>>> GetSalesTrend(DateTime startDate, DateTime endDate)
        {
            var trendSales = await _context.Sales
                .AsNoTracking()
                .Include(s => s.Reversal)
                .Include(s => s.CreditPayments)
                .Include(s => s.CreditAdjustments)
                .Where(s => s.TransactionDate >= startDate && s.TransactionDate < endDate && !_context.SaleReversals.Any(r => r.OriginalSaleID == s.SaleID))
                .ToListAsync();

            // Credit sales only contribute what has been collected, matching the KPI Total Sales
            var trend = trendSales
                .GroupBy(s => s.TransactionDate.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    TotalSales = g.Sum(x => CreditCollectionsController.GetRealizedSaleAmount(x))
                })
                .OrderBy(x => x.Date)
                .ToList();

            return trend.Select(x => new Dictionary<string, object>
            {
                { "Date", x.Date },
                { "TotalSales", x.TotalSales }
            }).ToList();
        }

        private async Task<List<Dictionary<string, object>>> GetServiceBreakdown(DateTime startDate, DateTime endDate)
        {
            var totalServices = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID &&
                       s.TransactionDate >= startDate &&
                       s.TransactionDate < endDate && !_context.SaleReversals.Any(r => r.OriginalSaleID == s.SaleID)))
                .CountAsync();

            if (totalServices == 0)
                return new List<Dictionary<string, object>>();

            var breakdown = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID &&
                       s.TransactionDate >= startDate &&
                       s.TransactionDate < endDate && !_context.SaleReversals.Any(r => r.OriginalSaleID == s.SaleID)))
                .Where(sd => !string.IsNullOrEmpty(sd.ServiceType))
                .GroupBy(sd => sd.ServiceType)
                .Select(g => new
                {
                    ServiceType = g.Key,
                    Count = g.Count(),
                    Percentage = (g.Count() * 100.0 / totalServices)
                })
                .ToListAsync();

            return breakdown.Select(x => new Dictionary<string, object>
            {
                { "ServiceType", x.ServiceType },
                { "Count", x.Count },
                { "Percentage", x.Percentage }
            }).ToList();
        }

        private async Task<List<Dictionary<string, object>>> GetInventoryCategoriesDistribution()
        {
            var categoriesDistribution = await _context.Inventory
                .Include(i => i.CategoryNavigation)
                .Where(i => i.Category != null)
                .GroupBy(i => i.Category)
                .Select(g => new
                {
                    Category = g.Key,
                    Count = g.Count(),
                    TotalQuantity = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.Count)
                .ToListAsync();

            return categoriesDistribution.Select(x => new Dictionary<string, object>
            {
                { "Category", x.Category ?? "Unknown" },
                { "Count", x.Count },
                { "TotalQuantity", x.TotalQuantity }
            }).ToList();
        }

        private async Task<List<dynamic>> GetPaperConsumption(DateTime startDate, DateTime endDate)
        {
            var consumption = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID &&
                       s.TransactionDate >= startDate && s.TransactionDate < endDate && !_context.SaleReversals.Any(r => r.OriginalSaleID == s.SaleID)))
                .Where(sd => sd.ItemID.HasValue)
                .Join(_context.Inventory, sd => sd.ItemID, i => i.ItemID, (sd, i) => new { sd, i })
                .GroupBy(x => x.i.ItemName)
                .Select(g => new
                {
                    ItemName = g.Key,
                    TotalQuantity = g.Sum(x => x.sd.Quantity)
                })
                .OrderByDescending(x => x.TotalQuantity)
                .ToListAsync();

            return consumption.Cast<dynamic>().ToList();
        }

        // Removed .Take(10) to get ALL data for pagination
        private async Task<List<dynamic>> GetLowStockItems()
        {
            var lowStock = await _context.Inventory
                .Where(i => i.Status == "Low Stock" || i.Status == "Out of Stock")
                .Select(i => new
                {
                    ItemName = i.ItemName,
                    Quantity = i.Quantity,
                    ReorderLevel = i.ReorderLevel,
                    Status = i.Status
                })
                .OrderBy(x => x.Quantity)
                .ToListAsync();

            return lowStock.Cast<dynamic>().ToList();
        }

        // ADJUSTED: Removed .Take(5) to get ALL data for pagination
        private async Task<List<dynamic>> GetTopSellingProducts(DateTime startDate, DateTime endDate)
        {
            var topProducts = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID &&
                       s.TransactionDate >= startDate && s.TransactionDate < endDate && !_context.SaleReversals.Any(r => r.OriginalSaleID == s.SaleID)))
                .Where(sd => sd.ItemID.HasValue && sd.ServiceType == null)
                .Include(sd => sd.Item)
                .ToListAsync();

            var validItems = topProducts
                .Where(x => x.Item != null && !string.IsNullOrEmpty(x.Item.ItemName))
                .ToList();

            if (!validItems.Any())
                return new List<dynamic>();

            var result = validItems
                .GroupBy(x => x.ItemID)
                .Select(g => new
                {
                    ItemID = g.Key ?? 0,
                    ItemName = g.FirstOrDefault()?.Item?.ItemName ?? "Unknown Item",
                    TotalSold = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.TotalSold)
                .Cast<dynamic>()
                .ToList();

            return result;
        }

        private async Task<List<dynamic>> GetTopServices(DateTime startDate, DateTime endDate)
        {
            var topServices = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID &&
                       s.TransactionDate >= startDate &&
                       s.TransactionDate < endDate && !_context.SaleReversals.Any(r => r.OriginalSaleID == s.SaleID)))
                .Where(sd => !string.IsNullOrEmpty(sd.ServiceType))
                .GroupBy(sd => sd.ServiceType)
                .Select(g => new
                {
                    ServiceType = g.Key,
                    Count = g.Count()
                })
                .OrderByDescending(x => x.Count)
                .Take(5)
                .ToListAsync();

            return topServices.Cast<dynamic>().ToList();
        }

        private async Task<string?> GetForecastDataAsync()
        {
            try
            {
                var forecastSales = await _context.Sales
                    .AsNoTracking()
                    .Include(s => s.Reversal)
                    .Include(s => s.CreditPayments)
                    .Include(s => s.CreditAdjustments)
                    .Where(s => !_context.SaleReversals.Any(r => r.OriginalSaleID == s.SaleID))
                    .ToListAsync();

                var salesData = forecastSales
                    .GroupBy(s => s.TransactionDate.Date)
                    .Select(g => new
                    {
                        Date = g.Key,
                        TotalSales = g.Sum(x => CreditCollectionsController.GetRealizedSaleAmount(x))
                    })
                    .OrderBy(x => x.Date)
                    .ToList();

                if (salesData.Count < 14)
                {
                    _logger.LogWarning(
                        "Not enough historical sales data for forecasting. Only {Count} days available.",
                        salesData.Count
                    );
                    return null;
                }

                var forecastInput = salesData
                    .Select(x => new
                    {
                        ds = x.Date.ToString("yyyy-MM-dd"),
                        y = x.TotalSales
                    })
                    .ToList();

                //var jsonData = JsonConvert.SerializeObject(forecastInput);
                //var client = _httpClientFactory.CreateClient("ForecastAPI");
                //var content = new StringContent(jsonData, Encoding.UTF8, "application/json");
                //var response = await client.PostAsync("forecast", content);
                var responseBody = await _pythonApiClient.CallForecastAsync(forecastInput);
                _logger.LogInformation("Forecast API response: {Response}", responseBody);

                //if (!response.IsSuccessStatusCode)
                //{
                //    _logger.LogWarning(
                //        "Forecast API returned {StatusCode}: {Response}",
                //        response.StatusCode,
                //        responseBody
                //    );
                //    return null;
                //}

                return responseBody;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling Forecast API");
                return null;
            }
        }

        public IActionResult TopProducts()
        {
            var topProducts = _context.SalesDetails
                .Where(sd => sd.ItemID.HasValue && sd.ServiceType == null && !_context.SaleReversals.Any(r => r.OriginalSaleID == sd.SaleID))
                .Include(sd => sd.Item)
                .ToList()
                .GroupBy(x => x.ItemID)
                .Select(g => new
                {
                    ItemID = g.Key,
                    ItemName = g.First().Item.ItemName,
                    TotalSold = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.TotalSold)
                .Take(5)
                .Cast<dynamic>()
                .ToList();

            return Json(topProducts);
        }

        // Generic pagination helper
        private List<List<T>> PaginateData<T>(List<T> data, int pageSize)
        {
            var pages = new List<List<T>>();
            for (int i = 0; i < data.Count; i += pageSize)
            {
                pages.Add(data.Skip(i).Take(pageSize).ToList());
            }
            return pages.Any() ? pages : new List<List<T>> { new List<T>() };
        }
    }
}