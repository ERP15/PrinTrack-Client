using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Data;
using PrintTrack.Models;
using PrintTrack.Services;
using System.Collections.Concurrent;
using System.Security.Claims;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;


namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Staff")]
    public class SalesController : Controller
    {
        private const decimal MaxTransactionAmount = 999999.99m;
        private const int MaxServiceUnits = 10000;
        private static readonly ConcurrentDictionary<string, byte> _inFlightSales = new();
        private static readonly HashSet<string> ValidServiceTypes = new(StringComparer.Ordinal)
        {
            "Printing", "Photocopy", "Lamination", "Wholesale Printing Service"
        };
        private static readonly HashSet<string> ValidWholesaleTypes = new(StringComparer.Ordinal)
        {
            "Bond Paper", "Carbonless Print", "Newsprint"
        };
        private static readonly HashSet<string> ValidWholesaleSizes = new(StringComparer.OrdinalIgnoreCase)
        {
            "Short", "Long"
        };
        private static readonly HashSet<string> ValidCarbonlessBookletSizes = new(
            PaperVariantCatalog.CarbonlessBookletSizes,
            StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> ValidCarbonlessPlies = new(
            PaperVariantCatalog.CarbonlessBookletPlies,
            StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> ValidBookletLayerColors = new(StringComparer.OrdinalIgnoreCase)
        {
            "White", "Yellow", "Blue", "Green", "Pink", "N/A"
        };
        private static readonly IReadOnlyDictionary<string, decimal> DefaultWholesalePrices =
            PaperVariantCatalog.DefaultWholesaleServicePrices;
        private static readonly HashSet<string> ValidPaperSizes = new(StringComparer.Ordinal)
        {
            "A4", "A3", "Short", "Long", "Legal"
        };
        private static readonly HashSet<string> ValidLaminationSizes = new(StringComparer.OrdinalIgnoreCase)
        {
            "A4", "A3", "Short", "Long", "Legal", "ID Size", "Roll"
        };
        private static readonly HashSet<string> ValidPrintColors = new(StringComparer.Ordinal)
        {
            "Black & White",
            "Colored - Low",
            "Colored - Medium",
            "Colored - Full"
        };
        private static readonly HashSet<string> ValidPrintSides = new(StringComparer.Ordinal)
        {
            "Single Side", "Back-to-Back"
        };
        private static readonly HashSet<string> ValidLaminationTypes = new(StringComparer.Ordinal)
        {
            "Matte", "Glossy", "Satin"
        };

        private readonly ApplicationDBContext _context;

        public SalesController(ApplicationDBContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var items = _context.Inventory.ToList();
            return View(items);
        }

        public IActionResult Sales()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SaveSale([FromBody] SaleRequest request)
        {
            if (request == null)
            {
                return Json(new { success = false, message = "Invalid transaction request." });
            }

            // Get current user ID from claims
            var userIdClaim = User.FindFirst("UserId");
            if (userIdClaim == null || !int.TryParse(userIdClaim.Value, out int userId))
            {
                return Json(new { success = false, message = "User information not found" });
            }

            // Validate idempotency key to prevent duplicate submissions
            var idempotencyKey = !string.IsNullOrWhiteSpace(request.IdempotencyKey)
                ? request.IdempotencyKey.Trim()
                : Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();

            if (!IsValidIdempotencyKey(idempotencyKey))
            {
                return Json(new { success = false, message = "Invalid or missing transaction submission key." });
            }

            var inFlightKey = $"{userId}:{idempotencyKey}";
            if (!_inFlightSales.TryAdd(inFlightKey, 0))
            {
                return Conflict(new
                {
                    success = false,
                    duplicate = true,
                    message = "This transaction is already being processed."
                });
            }

            try
            {
                var existingSale = _context.Sales
                    .AsNoTracking()
                    .FirstOrDefault(s => s.ProcessedBy == userId && s.IdempotencyKey == idempotencyKey);

                if (existingSale != null)
                {
                    return Conflict(new
                    {
                        success = false,
                        duplicate = true,
                        message = "This transaction has already been processed.",
                        saleId = existingSale.SaleID
                    });
                }

                var cartItems = request.CartItems ?? new List<SalesDetails>();
                var paymentMethod = request.PaymentMethod;

                if (cartItems.Count == 0)
                {
                    return Json(new { success = false, message = "At least one item or service is required." });
                }

                if (request.GrandTotal <= 0 || cartItems.Any(item =>
                    item.Quantity < 1 ||
                    (item.Quantity > MaxServiceUnits &&
                     item.ServiceType != "Printing" &&
                     item.ServiceType != "Photocopy") ||
                    item.UnitPrice <= 0 ||
                    item.SubTotal <= 0))
                {
                    return Json(new { success = false, message = "Transaction items must have valid quantities and prices." });
                }

                if (paymentMethod != "Cash" && paymentMethod != "GCash" && paymentMethod != "Credit")
                {
                    return Json(new { success = false, message = "Invalid payment method." });
                }

                if (cartItems.Any(item =>
                    (item.ServiceType != null &&
                     (!ValidServiceTypes.Contains(item.ServiceType) || item.ItemID.HasValue)) ||
                    (item.ServiceType == null && !item.ItemID.HasValue)))
                {
                    return Json(new { success = false, message = "Invalid item or service selection." });
                }

                // Validate credit fields upfront
                string? trimmedClientName = null;
                if (paymentMethod == "Credit")
                {
                    if (string.IsNullOrWhiteSpace(request.ClientName))
                    {
                        return Json(new { success = false, message = "Client name is required for credit sales" });
                    }

                    trimmedClientName = request.ClientName.Trim();
                    if (trimmedClientName.Length > 100)
                    {
                        return Json(new { success = false, message = "Client name is too long." });
                    }

                    if (request.DueDate == null || request.DueDate <= DateTime.Now)
                    {
                        return Json(new { success = false, message = "Due date must be in the future" });
                    }
                }

                using var transaction = _context.Database.BeginTransaction();
                try
                {
                    var duplicateInTx = _context.Sales
                        .AsNoTracking()
                        .FirstOrDefault(s => s.ProcessedBy == userId && s.IdempotencyKey == idempotencyKey);

                    if (duplicateInTx != null)
                    {
                        return Conflict(new
                        {
                            success = false,
                            duplicate = true,
                            message = "This transaction has already been processed.",
                            saleId = duplicateInTx.SaleID
                        });
                    }

                    var hasServiceItems = cartItems.Any(item => item.ServiceType != null);
                    var activeServicePrices = hasServiceItems
                        ? _context.ServicePrices.AsNoTracking().Where(sp => sp.IsActive).ToList()
                        : new List<ServicePrice>();

                    List<int> printablePaperCategoryIds = new();
                    if (cartItems.Any(item => item.ServiceType == "Printing" || item.ServiceType == "Photocopy"))
                    {
                        printablePaperCategoryIds = _context.Categories
                            .AsNoTracking()
                            .Where(c =>
                                c.CategoryName == PaperVariantCatalog.BondPaper ||
                                c.CategoryName == PaperVariantCatalog.CopyPaper70Gsm ||
                                c.CategoryName == "Copy Paper" ||
                                c.CategoryName == "Copy Paper - 70 GSM")
                            .Select(c => c.CategoryID)
                            .ToList();
                    }

                    var retailItemIds = cartItems
                        .Where(item => item.ItemID.HasValue)
                        .Select(item => item.ItemID!.Value)
                        .Distinct()
                        .ToList();

                    var requestedPaperItemIds = cartItems
                        .Where(item => item.ServiceType == "Printing" ||
                                       item.ServiceType == "Photocopy" ||
                                       item.ServiceType == "Wholesale Printing Service")
                        .Select(item => TryGetPaperItemId(item.ServiceDetails, out var paperItemId) ? (int?)paperItemId : null)
                        .Where(itemId => itemId.HasValue)
                        .Select(itemId => itemId!.Value);

                    var hasWholesaleItems = cartItems.Any(item => item.ServiceType == "Wholesale Printing Service");
                    var wholesaleInventoryItems = hasWholesaleItems
                        ? _context.Inventory
                            .AsNoTracking()
                            .Include(i => i.CategoryNavigation)
                            .ToList()
                            .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == "wholesale")
                            .ToList()
                        : new List<Inventory>();

                    var wholesaleMatchedItemIds = new List<int>();
                    if (hasWholesaleItems)
                    {
                        foreach (var item in cartItems.Where(i => i.ServiceType == "Wholesale Printing Service"))
                        {
                            if (TryGetWholesaleBookletColorRequirements(item.ServiceDetails, item.Quantity, out var bookletWholesaleType, out var basePaperSize, out var colorReqs))
                            {
                                foreach (var req in colorReqs)
                                {
                                    var matched = FindMatchingWholesaleBookletItem(
                                        wholesaleInventoryItems,
                                        bookletWholesaleType,
                                        basePaperSize,
                                        req.Layer,
                                        req.Color);
                                    if (matched != null)
                                    {
                                        wholesaleMatchedItemIds.Add(matched.ItemID);
                                    }
                                }
                            }
                            else if (TryGetNewsprintSize(item.ServiceDetails, out var newsprintSize))
                            {
                                var matchedNewsprint = FindMatchingWholesaleNewsprintItem(wholesaleInventoryItems, newsprintSize);
                                if (matchedNewsprint != null)
                                {
                                    wholesaleMatchedItemIds.Add(matchedNewsprint.ItemID);
                                }
                            }
                        }
                    }

                    var inventoryIdsToLock = retailItemIds
                        .Concat(requestedPaperItemIds)
                        .Concat(wholesaleMatchedItemIds)
                        .Distinct()
                        .OrderBy(id => id)
                        .ToList();

                    // Lock all affected inventory rows in ascending ItemID order to prevent overselling.
                    var lockedInventory = new Dictionary<int, Inventory>(inventoryIdsToLock.Count);
                    foreach (var itemId in inventoryIdsToLock)
                    {
                        var lockedItem = _context.Inventory
                            .FromSqlRaw("SELECT * FROM `Inventory` WHERE `ItemID` = {0} FOR UPDATE", itemId)
                            .AsTracking()
                            .FirstOrDefault();

                        if (lockedItem != null)
                        {
                            lockedInventory[itemId] = lockedItem;
                        }
                    }

                    var validatedLines = new List<SalesDetails>(cartItems.Count);
                    var requestedRetailQuantities = new Dictionary<int, int>();

                    foreach (var item in cartItems)
                    {
                        if (item.ItemID.HasValue)
                        {
                            if (!lockedInventory.TryGetValue(item.ItemID.Value, out var inventoryItem))
                            {
                                return Json(new { success = false, message = $"Item with ID {item.ItemID} not found" });
                            }

                            if (inventoryItem.Status != null &&
                                inventoryItem.Status != "Active" &&
                                inventoryItem.Status != "Low Stock")
                            {
                                return Json(new { success = false, message = $"Item {inventoryItem.ItemName} is not available" });
                            }

                            requestedRetailQuantities.TryGetValue(inventoryItem.ItemID, out var cumulativeQty);
                            cumulativeQty += item.Quantity;
                            if (cumulativeQty > inventoryItem.Quantity)
                            {
                                return Json(new { success = false, message = $"Not enough stock for item {inventoryItem.ItemName}" });
                            }
                            requestedRetailQuantities[inventoryItem.ItemID] = cumulativeQty;

                            // Preserve existing retail price validation using trusted database values
                            if (item.UnitPrice != inventoryItem.UnitPrice)
                            {
                                return Json(new { success = false, message = $"Invalid price for item {inventoryItem.ItemName}" });
                            }

                            var trustedUnitPrice = inventoryItem.UnitPrice;
                            var trustedSubTotal = Math.Round(trustedUnitPrice * item.Quantity, 2, MidpointRounding.AwayFromZero);

                            if (trustedSubTotal <= 0 || trustedSubTotal > MaxTransactionAmount)
                            {
                                return Json(new { success = false, message = "Transaction amount exceeds maximum allowed limit." });
                            }

                            if (Math.Round(item.SubTotal, 2, MidpointRounding.AwayFromZero) != trustedSubTotal)
                            {
                                return Json(new { success = false, message = $"Invalid subtotal for item {inventoryItem.ItemName}" });
                            }

                            validatedLines.Add(new SalesDetails
                            {
                                ItemID = inventoryItem.ItemID,
                                ItemName = PaperVariantCatalog.FormatDisplayName(inventoryItem),
                                Quantity = item.Quantity,
                                UnitPrice = trustedUnitPrice,
                                SubTotal = trustedSubTotal,
                                ServiceType = null,
                                ServiceDetails = null
                            });
                        }
                        else
                        {
                            // Calculate and validate service prices on the server using trusted database values
                            if (!TryValidateAndCalculateServiceLine(
                                    item,
                                    activeServicePrices,
                                    printablePaperCategoryIds,
                                    out var validatedServiceLine,
                                    out var serviceError))
                            {
                                return Json(new { success = false, message = serviceError });
                            }

                            validatedLines.Add(validatedServiceLine!);
                        }
                    }

                    var requestedPaperQuantities = new Dictionary<int, long>();
                    foreach (var line in validatedLines.Where(line =>
                                 line.ServiceType == "Printing" ||
                                 line.ServiceType == "Photocopy" ||
                                 line.ServiceType == "Wholesale Printing Service"))
                    {
                        if (line.ServiceType == "Wholesale Printing Service")
                        {
                            if (TryGetWholesaleBookletColorRequirements(line.ServiceDetails, line.Quantity, out var bookletWholesaleType, out var basePaperSize, out var colorRequirements))
                            {
                                foreach (var req in colorRequirements)
                                {
                                    var matchedWholesaleItem = FindMatchingWholesaleBookletItem(
                                        wholesaleInventoryItems,
                                        bookletWholesaleType,
                                        basePaperSize,
                                        req.Layer,
                                        req.Color);
                                    if (matchedWholesaleItem == null || !lockedInventory.TryGetValue(matchedWholesaleItem.ItemID, out var lockedWholesaleItem))
                                    {
                                        continue;
                                    }

                                    requestedPaperQuantities.TryGetValue(lockedWholesaleItem.ItemID, out var cumulativeWholesaleQty);
                                    cumulativeWholesaleQty += req.Quantity;
                                    if (cumulativeWholesaleQty > lockedWholesaleItem.Quantity)
                                    {
                                        return Json(new
                                        {
                                            success = false,
                                            message = $"Not enough stock for {PaperVariantCatalog.FormatDisplayName(lockedWholesaleItem)} (available: {lockedWholesaleItem.Quantity}, needed: {cumulativeWholesaleQty})."
                                        });
                                    }

                                    requestedPaperQuantities[lockedWholesaleItem.ItemID] = cumulativeWholesaleQty;
                                }
                                continue;
                            }

                            if (TryGetPaperItemId(line.ServiceDetails, out var wholesalePaperItemId))
                            {
                                if (!lockedInventory.TryGetValue(wholesalePaperItemId, out var wholesalePaperItem))
                                {
                                    return Json(new { success = false, message = "Unable to verify the selected paper stock." });
                                }

                                requestedPaperQuantities.TryGetValue(wholesalePaperItemId, out var cumulativeReams);
                                cumulativeReams += line.Quantity;
                                if (cumulativeReams > wholesalePaperItem.Quantity)
                                {
                                    return Json(new { success = false, message = $"Not enough stock for {wholesalePaperItem.ItemName} (available: {wholesalePaperItem.Quantity}, needed: {cumulativeReams})." });
                                }

                                requestedPaperQuantities[wholesalePaperItemId] = cumulativeReams;
                                continue;
                            }

                            if (TryGetNewsprintSize(line.ServiceDetails, out var matchedNewsprintSize))
                            {
                                var matchedNewsprintItem = FindMatchingWholesaleNewsprintItem(wholesaleInventoryItems, matchedNewsprintSize);
                                if (matchedNewsprintItem != null && lockedInventory.TryGetValue(matchedNewsprintItem.ItemID, out var lockedNewsprintItem))
                                {
                                    requestedPaperQuantities.TryGetValue(lockedNewsprintItem.ItemID, out var cumulativeReams);
                                    cumulativeReams += line.Quantity;
                                    if (cumulativeReams > lockedNewsprintItem.Quantity)
                                    {
                                        return Json(new { success = false, message = $"Not enough stock for {lockedNewsprintItem.ItemName} (available: {lockedNewsprintItem.Quantity}, needed: {cumulativeReams})." });
                                    }

                                    requestedPaperQuantities[lockedNewsprintItem.ItemID] = cumulativeReams;
                                }
                            }
                            continue;
                        }

                        if (!TryGetPaperUsage(line.ServiceDetails, out var paperItemId, out var paperSheets) ||
                            line.Quantity != paperSheets ||
                            !lockedInventory.TryGetValue(paperItemId, out var paperItem))
                        {
                            return Json(new { success = false, message = "Unable to verify the selected paper stock." });
                        }

                        requestedPaperQuantities.TryGetValue(paperItemId, out var cumulativeSheets);
                        cumulativeSheets += paperSheets;
                        if (cumulativeSheets > paperItem.Quantity)
                        {
                            return Json(new { success = false, message = $"Not enough paper stock for {paperItem.ItemName}." });
                        }

                        requestedPaperQuantities[paperItemId] = cumulativeSheets;
                    }

                    foreach (var paperRequirement in requestedPaperQuantities)
                    {
                        requestedRetailQuantities.TryGetValue(paperRequirement.Key, out var retailQuantity);
                        if (paperRequirement.Value + retailQuantity > lockedInventory[paperRequirement.Key].Quantity)
                        {
                            return Json(new
                            {
                                success = false,
                                message = $"Not enough combined stock for {lockedInventory[paperRequirement.Key].ItemName}."
                            });
                        }
                    }

                    var serverGrandTotal = Math.Round(validatedLines.Sum(line => line.SubTotal), 2, MidpointRounding.AwayFromZero);
                    if (serverGrandTotal <= 0 || serverGrandTotal > MaxTransactionAmount)
                    {
                        return Json(new { success = false, message = "Transaction total is invalid." });
                    }

                    if (Math.Round(request.GrandTotal, 2, MidpointRounding.AwayFromZero) != serverGrandTotal)
                    {
                        return Json(new { success = false, message = "Transaction total is invalid." });
                    }

                    // Create new sale using server-calculated total
                    var sale = new Sales()
                    {
                        TransactionDate = DateTime.Now,
                        TotalAmount = serverGrandTotal,
                        ProcessedBy = userId,
                        PaymentMethod = paymentMethod,
                        PaymentStatus = paymentMethod == "Credit" ? "Unpaid" : "Paid",
                        ApprovalStatus = "Pending",
                        IdempotencyKey = idempotencyKey
                    };

                    if (paymentMethod == "Credit")
                    {
                        sale.ClientName = trimmedClientName;
                        sale.DueDate = request.DueDate;
                    }

                    _context.Sales.Add(sale);
                    _context.SaveChanges();

                    // Save sale details and update inventory
                    var stockChanges = new List<object>();
                    var paperStockChanges = new List<object>();
                    foreach (var line in validatedLines)
                    {
                        line.SaleID = sale.SaleID;
                        _context.SalesDetails.Add(line);

                        // Only update inventory for retail items (when ItemID is not null)
                        if (line.ItemID.HasValue)
                        {
                            var inventoryItem = lockedInventory[line.ItemID.Value];
                            if (inventoryItem.Quantity < line.Quantity)
                            {
                                transaction.Rollback();
                                return Json(new { success = false, message = $"Not enough stock for item {inventoryItem.ItemName}" });
                            }

                            var previousQuantity = inventoryItem.Quantity;
                            inventoryItem.Quantity -= line.Quantity;
                            var newQuantity = inventoryItem.Quantity;
                            inventoryItem.Status ??= "Active";

                            if (inventoryItem.Quantity <= inventoryItem.ReorderLevel)
                            {
                                inventoryItem.Status = "Low Stock";
                            }

                            var displayName = PaperVariantCatalog.FormatDisplayName(inventoryItem);
                            var movementItemName = displayName.Length <= 100 ? displayName : displayName.Substring(0, 100);

                            stockChanges.Add(new
                            {
                                inventoryItem.ItemID,
                                ItemName = displayName,
                                inventoryItem.Category,
                                Variant = PaperVariantCatalog.FormatVariantSummary(inventoryItem),
                                inventoryItem.Size,
                                inventoryItem.Layer,
                                inventoryItem.Color,
                                PreviousQuantity = previousQuantity,
                                NewQuantity = newQuantity
                            });

                            _context.StockMovements.Add(new StockMovement
                            {
                                ItemID = inventoryItem.ItemID,
                                ItemName = movementItemName,
                                UserId = userId,
                                SaleID = sale.SaleID,
                                ChangeType = "Sale",
                                PreviousQuantity = previousQuantity,
                                NewQuantity = newQuantity,
                                QuantityChange = newQuantity - previousQuantity,
                                Reason = $"Stock deducted for Sale #{sale.SaleID}",
                                CreatedAt = sale.TransactionDate
                            });
                        }
                    }

                    foreach (var requirement in requestedPaperQuantities.OrderBy(entry => entry.Key))
                    {
                        var inventoryItem = lockedInventory[requirement.Key];
                        var previousQuantity = inventoryItem.Quantity;
                        inventoryItem.Quantity -= (int)requirement.Value;
                        inventoryItem.Status ??= "Active";
                        if (inventoryItem.Quantity <= 0)
                        {
                            inventoryItem.Status = "Out of Stock";
                        }
                        else if (inventoryItem.Quantity <= inventoryItem.ReorderLevel)
                        {
                            inventoryItem.Status = "Low Stock";
                        }

                        var displayName = PaperVariantCatalog.FormatDisplayName(inventoryItem);
                        var movementItemName = displayName.Length <= 100 ? displayName : displayName.Substring(0, 100);

                        paperStockChanges.Add(new
                        {
                            inventoryItem.ItemID,
                            ItemName = displayName,
                            inventoryItem.Category,
                            Variant = PaperVariantCatalog.FormatVariantSummary(inventoryItem),
                            PreviousQuantity = previousQuantity,
                            NewQuantity = inventoryItem.Quantity,
                            PaperSheetsUsed = requirement.Value
                        });

                        _context.StockMovements.Add(new StockMovement
                        {
                            ItemID = inventoryItem.ItemID,
                            ItemName = movementItemName,
                            UserId = userId,
                            SaleID = sale.SaleID,
                            ChangeType = "Sale",
                            PreviousQuantity = previousQuantity,
                            NewQuantity = inventoryItem.Quantity,
                            QuantityChange = inventoryItem.Quantity - previousQuantity,
                            Reason = $"Paper sheets used for Sale #{sale.SaleID}",
                            CreatedAt = sale.TransactionDate
                        });
                    }

                    _context.SaveChanges();
                    _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                        actor: User,
                        action: $"Recorded sale #{sale.SaleID} for {serverGrandTotal:N2} ({paymentMethod}).",
                        entityType: "Sale",
                        entityId: sale.SaleID.ToString(),
                        afterValues: new
                        {
                            sale.TotalAmount,
                            sale.PaymentMethod,
                            sale.PaymentStatus,
                            sale.ClientName,
                            ItemCount = validatedLines.Count,
                            RetailStockChanges = stockChanges,
                            PaperStockChanges = paperStockChanges
                        },
                        timestamp: sale.TransactionDate,
                        explicitUserId: userId));
                    _context.SaveChanges();
                    transaction.Commit();

                    return Json(new { success = true, message = "Transaction saved successfully", saleId = sale.SaleID });
                }
                catch (DbUpdateConcurrencyException)
                {
                    transaction.Rollback();
                    return Conflict(new
                    {
                        success = false,
                        message = "Stock levels changed during checkout. Please review item availability and try again."
                    });
                }
                catch (DbUpdateException ex)
                {
                    transaction.Rollback();

                    var existingAfterConflict = _context.Sales
                        .AsNoTracking()
                        .FirstOrDefault(s => s.ProcessedBy == userId && s.IdempotencyKey == idempotencyKey);

                    if (existingAfterConflict != null)
                    {
                        return Conflict(new
                        {
                            success = false,
                            duplicate = true,
                            message = "This transaction has already been processed.",
                            saleId = existingAfterConflict.SaleID
                        });
                    }

                    var inner = ex.InnerException?.Message ?? ex.Message;
                    return Json(new { success = false, message = $"Error: {inner}" });
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    var inner = ex.InnerException?.Message ?? ex.Message;
                    return Json(new { success = false, message = $"Error: {inner}" });
                }
            }
            finally
            {
                _inFlightSales.TryRemove(inFlightKey, out _);
            }
        }

        private bool TryValidateAndCalculateServiceLine(
            SalesDetails submittedItem,
            List<ServicePrice> activeServicePrices,
            List<int> printablePaperCategoryIds,
            out SalesDetails? validatedLine,
            out string errorMessage)
        {
            validatedLine = null;
            errorMessage = string.Empty;

            var serviceType = submittedItem.ServiceType!;
            if (string.IsNullOrWhiteSpace(submittedItem.ServiceDetails))
            {
                errorMessage = "Service details are required.";
                return false;
            }

            JsonDocument serviceDoc;
            try
            {
                serviceDoc = JsonDocument.Parse(submittedItem.ServiceDetails);
            }
            catch (JsonException)
            {
                errorMessage = "Invalid service details.";
                return false;
            }

            using (serviceDoc)
            {
                if (serviceDoc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    errorMessage = "Invalid service details.";
                    return false;
                }

                var root = serviceDoc.RootElement;
                decimal trustedUnitPrice;
                var priceCoversWholeService = false;
                string normalizedDetails;

                if (serviceType == "Printing" || serviceType == "Photocopy")
                {
                    if (!TryGetPositiveIntProperty(root, "PaperType", allowString: true, out var paperItemId))
                    {
                        errorMessage = "A valid paper item is required.";
                        return false;
                    }

                    var expectedCategoryKey = serviceType == "Printing" ? "printing" : "photocopy";
                    var paperItem = _context.Inventory
                        .AsNoTracking()
                        .Include(i => i.CategoryNavigation)
                        .FirstOrDefault(i =>
                            i.ItemID == paperItemId &&
                            (i.Status == null || i.Status == "Active" || i.Status == "Low Stock"));

                    if (paperItem == null ||
                        PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(paperItem) != expectedCategoryKey)
                    {
                        errorMessage = "Selected paper item is invalid or unavailable.";
                        return false;
                    }

                    if (!TryGetStringProperty(root, "PaperSize", out var paperSize) || !ValidPaperSizes.Contains(paperSize))
                    {
                        errorMessage = "Invalid paper size selected.";
                        return false;
                    }

                    if (!TryGetStringProperty(root, "PrintColor", out var printColor) || !ValidPrintColors.Contains(printColor))
                    {
                        errorMessage = "Invalid print color selected.";
                        return false;
                    }

                    if (!TryGetStringProperty(root, "PrintSide", out var printSide) || !ValidPrintSides.Contains(printSide))
                    {
                        errorMessage = "Invalid print side selected.";
                        return false;
                    }

                    if (!TryGetPositiveIntProperty(root, "PageCount", allowString: false, out var pageCount) || pageCount > MaxServiceUnits)
                    {
                        errorMessage = $"Page count must be a whole number from 1 to {MaxServiceUnits:N0}.";
                        return false;
                    }

                    if (!TryGetPositiveIntProperty(root, "Copies", allowString: false, out var copies) || copies > MaxServiceUnits)
                    {
                        errorMessage = $"Copies must be a whole number from 1 to {MaxServiceUnits:N0}.";
                        return false;
                    }

                    var priceEntry = activeServicePrices.FirstOrDefault(sp =>
                        string.Equals(sp.ServiceType, serviceType, StringComparison.Ordinal) &&
                        string.Equals(sp.OptionKey, printColor, StringComparison.Ordinal));

                    if (priceEntry == null || priceEntry.UnitPrice <= 0)
                    {
                        errorMessage = $"Pricing configuration for {serviceType} ({printColor}) was not found.";
                        return false;
                    }

                    var totalPages = (long)pageCount * copies;
                    var sheetsPerCopy = printSide == "Back-to-Back" ? (pageCount + 1L) / 2 : pageCount;
                    var totalPaperSheets = sheetsPerCopy * copies;
                    if (totalPaperSheets != submittedItem.Quantity)
                    {
                        errorMessage = "Paper sheet quantity must match the selected pages, copies, and print side.";
                        return false;
                    }

                    trustedUnitPrice = Math.Round(priceEntry.UnitPrice * totalPages, 2, MidpointRounding.AwayFromZero);
                    priceCoversWholeService = true;

                    normalizedDetails = JsonSerializer.Serialize(new
                    {
                        PaperType = paperItem.ItemID.ToString(),
                        PaperTypeLabel = PaperVariantCatalog.FormatDisplayName(paperItem),
                        PaperSize = paperSize,
                        PrintColor = printColor,
                        PageCount = pageCount,
                        Copies = copies,
                        PrintSide = printSide,
                        PaperNeeded = totalPaperSheets
                    });
                }
                else if (serviceType == "Lamination")
                {
                    if (!TryGetStringProperty(root, "Size", out var laminationSize))
                    {
                        errorMessage = "Please select a lamination size.";
                        return false;
                    }

                    if (!TryGetPositiveIntProperty(root, "Items", allowString: false, out var laminationItems) || laminationItems > MaxServiceUnits)
                    {
                        errorMessage = $"Lamination items must be a whole number from 1 to {MaxServiceUnits:N0}.";
                        return false;
                    }

                    if (laminationItems != submittedItem.Quantity)
                    {
                        errorMessage = "Lamination items count must match the cart quantity.";
                        return false;
                    }

                    TryGetPositiveIntProperty(root, "LaminationItemId", allowString: true, out var laminationItemId);
                    TryGetStringProperty(root, "LaminationItemLabel", out var laminationItemLabel);

                    // Resolve actual Lamination size and price configured in Admin Inventory -> Lamination
                    var laminationInventoryItems = _context.Inventory
                        .AsNoTracking()
                        .Include(i => i.CategoryNavigation)
                        .Where(i => i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
                        .ToList()
                        .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == "lamination")
                        .ToList();

                    Inventory? matchedLaminationItem = null;
                    if (laminationItemId > 0)
                    {
                        matchedLaminationItem = laminationInventoryItems.FirstOrDefault(i => i.ItemID == laminationItemId);
                    }
                    matchedLaminationItem ??= laminationInventoryItems.FirstOrDefault(i =>
                        !string.IsNullOrWhiteSpace(i.Size) &&
                        string.Equals(i.Size.Trim(), laminationSize, StringComparison.OrdinalIgnoreCase));

                    if (matchedLaminationItem != null && matchedLaminationItem.UnitPrice > 0)
                    {
                        trustedUnitPrice = Math.Round(matchedLaminationItem.UnitPrice, 2, MidpointRounding.AwayFromZero);
                        laminationItemId = matchedLaminationItem.ItemID;
                        if (string.IsNullOrWhiteSpace(laminationItemLabel))
                        {
                            laminationItemLabel = PaperVariantCatalog.FormatDisplayName(matchedLaminationItem);
                        }
                        if (!string.IsNullOrWhiteSpace(matchedLaminationItem.Size))
                        {
                            laminationSize = matchedLaminationItem.Size.Trim();
                        }
                    }
                    else
                    {
                        if (!ValidLaminationSizes.Contains(laminationSize))
                        {
                            errorMessage = "Invalid lamination size selected.";
                            return false;
                        }

                        var priceEntry = activeServicePrices.FirstOrDefault(sp =>
                            string.Equals(sp.ServiceType, "Lamination", StringComparison.Ordinal) &&
                            string.Equals(sp.OptionKey, "Default", StringComparison.Ordinal));

                        if (priceEntry == null || priceEntry.UnitPrice <= 0)
                        {
                            errorMessage = "Pricing configuration for Lamination was not found.";
                            return false;
                        }

                        trustedUnitPrice = Math.Round(priceEntry.UnitPrice, 2, MidpointRounding.AwayFromZero);
                    }

                    normalizedDetails = JsonSerializer.Serialize(new
                    {
                        LaminationItemId = laminationItemId > 0 ? laminationItemId.ToString() : null,
                        LaminationItemLabel = string.IsNullOrWhiteSpace(laminationItemLabel) ? null : laminationItemLabel,
                        Size = laminationSize,
                        Items = submittedItem.Quantity
                    });
                }
                else if (serviceType == "Wholesale Printing Service")
                {
                    if (!TryGetStringProperty(root, "WholesaleType", out var wholesaleType) ||
                        !ValidWholesaleTypes.Contains(wholesaleType))
                    {
                        errorMessage = "Please select a valid wholesale printing type.";
                        return false;
                    }

                    if (!TryGetPositiveIntProperty(root, "WholesaleQuantity", allowString: false, out var wholesaleQty) ||
                        wholesaleQty > MaxServiceUnits)
                    {
                        errorMessage = $"Quantity must be a whole number from 1 to {MaxServiceUnits:N0}.";
                        return false;
                    }

                    if (wholesaleQty != submittedItem.Quantity)
                    {
                        errorMessage = "Wholesale quantity must match the cart quantity.";
                        return false;
                    }

                    if (wholesaleType == "Bond Paper" || wholesaleType == "Carbonless Print")
                    {
                        if (!TryGetStringProperty(root, "PaperSize", out var rawSize) ||
                            !ValidCarbonlessBookletSizes.Contains(rawSize))
                        {
                            errorMessage = $"Please select a valid booklet size ({string.Join(", ", PaperVariantCatalog.CarbonlessBookletSizes)}).";
                            return false;
                        }

                        var normalizedSize = PaperVariantCatalog.CarbonlessBookletSizes
                            .First(s => s.Equals(rawSize.Trim(), StringComparison.OrdinalIgnoreCase));

                        if (!TryGetStringProperty(root, "Ply", out var rawPly) ||
                            !ValidCarbonlessPlies.Contains(rawPly))
                        {
                            errorMessage = $"Please select a valid ply/sets option ({string.Join(", ", PaperVariantCatalog.CarbonlessBookletPlies)}).";
                            return false;
                        }

                        var normalizedPly = PaperVariantCatalog.CarbonlessBookletPlies
                            .First(p => p.Equals(rawPly.Trim(), StringComparison.OrdinalIgnoreCase));

                        var plyMultiplier = normalizedPly switch
                        {
                            "50X2" => 2L,
                            "50X3" => 3L,
                            "50X4" => 4L,
                            "50X5" => 5L,
                            _ => 2L
                        };

                        if (!TryGetStringProperty(root, "TopColor", out var topColor) ||
                            !ValidBookletLayerColors.Contains(topColor))
                        {
                            errorMessage = "Please select a valid Top Color (White, Yellow, Blue, Green, Pink, or N/A).";
                            return false;
                        }

                        if (!TryGetStringProperty(root, "BottomColor", out var bottomColor) ||
                            !ValidBookletLayerColors.Contains(bottomColor))
                        {
                            errorMessage = "Please select a valid Bottom Color (White, Yellow, Blue, Green, Pink, or N/A).";
                            return false;
                        }

                        string? middle1Color = null;
                        if (plyMultiplier >= 3)
                        {
                            if (!TryGetStringProperty(root, "Middle1Color", out var parsedMiddle1) ||
                                !ValidBookletLayerColors.Contains(parsedMiddle1))
                            {
                                errorMessage = "Please select a valid Middle 1 Color (White, Yellow, Blue, Green, Pink, or N/A).";
                                return false;
                            }
                            middle1Color = parsedMiddle1.Trim();
                        }

                        string? middle2Color = null;
                        if (plyMultiplier >= 4)
                        {
                            if (!TryGetStringProperty(root, "Middle2Color", out var parsedMiddle2) ||
                                !ValidBookletLayerColors.Contains(parsedMiddle2))
                            {
                                errorMessage = "Please select a valid Middle 2 Color (White, Yellow, Blue, Green, Pink, or N/A).";
                                return false;
                            }
                            middle2Color = parsedMiddle2.Trim();
                        }

                        string? middle3Color = null;
                        if (plyMultiplier >= 5)
                        {
                            if (!TryGetStringProperty(root, "Middle3Color", out var parsedMiddle3) ||
                                !ValidBookletLayerColors.Contains(parsedMiddle3))
                            {
                                errorMessage = "Please select a valid Middle 3 Color (White, Yellow, Blue, Green, Pink, or N/A).";
                                return false;
                            }
                            middle3Color = parsedMiddle3.Trim();
                        }

                        var wholesaleOptionKey = PaperVariantCatalog.BuildWholesaleBookletOptionKey(wholesaleType, normalizedSize, normalizedPly, wholesaleQty);
                        var wholesaleUnitPrice = ResolveWholesaleUnitPrice(activeServicePrices, wholesaleOptionKey);
                        if (wholesaleUnitPrice <= 0)
                        {
                            errorMessage = $"Wholesale pricing configuration for {wholesaleOptionKey} was not found.";
                            return false;
                        }

                        var consumption = PaperVariantCatalog.CalculateWholesaleBookletPaperConsumption(normalizedSize, wholesaleQty);
                        var activeColorCount = new[] { topColor, middle1Color, middle2Color, middle3Color, bottomColor }
                            .Count(c => !string.IsNullOrWhiteSpace(c) && !string.Equals(c.Trim(), "N/A", StringComparison.OrdinalIgnoreCase));
                        var totalSheets = (long)consumption.SheetsPerColor * Math.Max(activeColorCount, 1);

                        trustedUnitPrice = Math.Round(wholesaleUnitPrice, 2, MidpointRounding.AwayFromZero);
                        priceCoversWholeService = false;

                        normalizedDetails = JsonSerializer.Serialize(new
                        {
                            WholesaleType = wholesaleType,
                            PaperSize = normalizedSize,
                            BasePaperSize = consumption.BasePaperSize,
                            Ply = normalizedPly,
                            TopColor = topColor.Trim(),
                            Middle1Color = middle1Color,
                            Middle2Color = middle2Color,
                            Middle3Color = middle3Color,
                            BottomColor = bottomColor.Trim(),
                            WholesaleOptionKey = wholesaleOptionKey,
                            WholesaleUnitPrice = wholesaleUnitPrice,
                            WholesaleQuantity = wholesaleQty,
                            SheetsPerColor = consumption.SheetsPerColor,
                            ReamsPerColor = consumption.ReamsPerColor,
                            PaperNeeded = totalSheets
                        });
                    }
                    else
                    {
                        if (!TryGetStringProperty(root, "PaperSize", out var rawSize) ||
                            !ValidWholesaleSizes.Contains(rawSize))
                        {
                            errorMessage = "Please select a valid paper size (Short or Long).";
                            return false;
                        }

                        var normalizedSize = string.Equals(rawSize, "Short", StringComparison.OrdinalIgnoreCase) ? "Short" : "Long";

                        Inventory? newsprintItem = null;
                        if (TryGetPositiveIntProperty(root, "PaperType", allowString: true, out var newsprintItemId))
                        {
                            newsprintItem = _context.Inventory
                                .AsNoTracking()
                                .Include(i => i.CategoryNavigation)
                                .FirstOrDefault(i =>
                                    i.ItemID == newsprintItemId &&
                                    (i.Status == null || i.Status == "Active" || i.Status == "Low Stock"));

                            if (newsprintItem == null || !IsWholesaleInventoryPaper(newsprintItem, PaperVariantCatalog.Newsprint))
                            {
                                errorMessage = "Selected newsprint item is invalid or unavailable.";
                                return false;
                            }
                        }

                        var wholesaleOptionKey = $"Newsprint - {normalizedSize}";
                        var wholesaleUnitPrice = ResolveWholesaleUnitPrice(activeServicePrices, wholesaleOptionKey);
                        if (wholesaleUnitPrice <= 0)
                        {
                            errorMessage = $"Wholesale pricing configuration for {wholesaleOptionKey} was not found.";
                            return false;
                        }

                        trustedUnitPrice = Math.Round(wholesaleUnitPrice, 2, MidpointRounding.AwayFromZero);
                        priceCoversWholeService = false;

                        TryGetStringProperty(root, "FormType", out var formType);
                        var normalizedFormType = string.IsNullOrWhiteSpace(formType)
                            ? null
                            : (formType.Length > 100 ? formType.Substring(0, 100) : formType);

                        normalizedDetails = JsonSerializer.Serialize(new
                        {
                            WholesaleType = wholesaleType,
                            FormType = normalizedFormType,
                            PaperType = newsprintItem?.ItemID.ToString(),
                            PaperTypeLabel = newsprintItem != null ? PaperVariantCatalog.FormatDisplayName(newsprintItem) : $"Newsprint ({normalizedSize})",
                            PaperSize = normalizedSize,
                            WholesaleOptionKey = wholesaleOptionKey,
                            WholesaleUnitPrice = wholesaleUnitPrice,
                            WholesaleQuantity = wholesaleQty
                        });
                    }
                }
                else
                {
                    errorMessage = "Invalid item or service selection.";
                    return false;
                }

                if (normalizedDetails.Length > 500)
                {
                    errorMessage = "Service details exceed maximum allowed length.";
                    return false;
                }

                if (trustedUnitPrice <= 0 || trustedUnitPrice > MaxTransactionAmount)
                {
                    errorMessage = "Calculated service price exceeds maximum allowed limit.";
                    return false;
                }

                var trustedSubTotal = priceCoversWholeService
                    ? trustedUnitPrice
                    : Math.Round(trustedUnitPrice * submittedItem.Quantity, 2, MidpointRounding.AwayFromZero);
                if (trustedSubTotal <= 0 || trustedSubTotal > MaxTransactionAmount)
                {
                    errorMessage = "Calculated service subtotal exceeds maximum allowed limit.";
                    return false;
                }

                // Never trust prices submitted by JavaScript or browser requests
                if (Math.Round(submittedItem.UnitPrice, 2, MidpointRounding.AwayFromZero) != trustedUnitPrice)
                {
                    errorMessage = $"Invalid price for service {serviceType}.";
                    return false;
                }

                if (Math.Round(submittedItem.SubTotal, 2, MidpointRounding.AwayFromZero) != trustedSubTotal)
                {
                    errorMessage = $"Invalid subtotal for service {serviceType}.";
                    return false;
                }

                validatedLine = new SalesDetails
                {
                    ItemID = null,
                    Quantity = submittedItem.Quantity,
                    UnitPrice = trustedUnitPrice,
                    SubTotal = trustedSubTotal,
                    ServiceType = serviceType,
                    ServiceDetails = normalizedDetails
                };

                return true;
            }
        }

        private static bool TryGetWholesaleBookletColorRequirements(
            string? serviceDetails,
            int bookletQty,
            out string wholesaleType,
            out string basePaperSize,
            out List<(string Layer, string Color, long Quantity)> requirements)
        {
            var results = new List<(string Layer, string Color, long Quantity)>();
            wholesaleType = string.Empty;
            basePaperSize = "Long";
            requirements = results;
            if (string.IsNullOrWhiteSpace(serviceDetails) || bookletQty < 1)
            {
                return false;
            }

            try
            {
                using var serviceDoc = JsonDocument.Parse(serviceDetails);
                var root = serviceDoc.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !TryGetStringProperty(root, "WholesaleType", out var parsedType) ||
                    (!string.Equals(parsedType, "Carbonless Print", StringComparison.OrdinalIgnoreCase) &&
                     !string.Equals(parsedType, "Bond Paper", StringComparison.OrdinalIgnoreCase)))
                {
                    return false;
                }

                wholesaleType = parsedType;
                TryGetStringProperty(root, "PaperSize", out var bookletSize);
                var consumption = PaperVariantCatalog.CalculateWholesaleBookletPaperConsumption(bookletSize, bookletQty);
                basePaperSize = consumption.BasePaperSize;
                var sheetsPerColor = (long)consumption.SheetsPerColor;

                void AddIfValid(string layer, string propertyName)
                {
                    if (TryGetStringProperty(root, propertyName, out var color) &&
                        !string.IsNullOrWhiteSpace(color) &&
                        !string.Equals(color, "N/A", StringComparison.OrdinalIgnoreCase))
                    {
                        results.Add((layer, color.Trim(), sheetsPerColor));
                    }
                }

                AddIfValid("Top", "TopColor");
                AddIfValid("Middle", "Middle1Color");
                AddIfValid("Middle", "Middle2Color");
                AddIfValid("Middle", "Middle3Color");
                AddIfValid("Bottom", "BottomColor");

                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static bool ContainsWordIgnoreCase(string? text, string word)
        {
            if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(word))
            {
                return false;
            }

            var index = 0;
            while ((index = text.IndexOf(word, index, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                var beforeOk = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
                var afterIndex = index + word.Length;
                var afterOk = afterIndex == text.Length || !char.IsLetterOrDigit(text[afterIndex]);
                if (beforeOk && afterOk)
                {
                    return true;
                }
                index += word.Length;
            }

            return false;
        }

        private static bool MatchesBasePaperSize(Inventory item, string basePaperSize)
        {
            return (!string.IsNullOrWhiteSpace(item.Size) &&
                    string.Equals(item.Size.Trim(), basePaperSize, StringComparison.OrdinalIgnoreCase)) ||
                   ContainsWordIgnoreCase(item.ItemName, basePaperSize);
        }

        private static bool MatchesWholesaleLayer(Inventory item, string layer)
        {
            return (!string.IsNullOrWhiteSpace(item.Layer) &&
                    string.Equals(item.Layer.Trim(), layer, StringComparison.OrdinalIgnoreCase)) ||
                   ContainsWordIgnoreCase(item.ItemName, layer);
        }

        private static bool MatchesWholesaleColor(Inventory item, string color)
        {
            return (!string.IsNullOrWhiteSpace(item.Color) &&
                    string.Equals(item.Color.Trim(), color, StringComparison.OrdinalIgnoreCase)) ||
                   ContainsWordIgnoreCase(item.ItemName, color);
        }

        private static Inventory? FindMatchingWholesaleBookletItem(
            List<Inventory> wholesaleItems,
            string wholesaleType,
            string basePaperSize,
            string layer,
            string color)
        {
            if (string.Equals(wholesaleType, "Bond Paper", StringComparison.OrdinalIgnoreCase))
            {
                return FindMatchingWholesaleBondPaperItem(wholesaleItems, basePaperSize, layer, color);
            }

            return FindMatchingWholesaleCarbonlessItem(wholesaleItems, basePaperSize, layer, color);
        }

        private static Inventory? FindMatchingWholesaleBondPaperItem(
            List<Inventory> wholesaleItems,
            string basePaperSize,
            string layer,
            string color)
        {
            var bondItems = wholesaleItems
                .Where(i => IsWholesaleInventoryPaper(i, PaperVariantCatalog.BondPaper))
                .ToList();

            if (bondItems.Count == 0)
            {
                return null;
            }

            var exactSizeLayerAndColor = bondItems
                .Where(i => MatchesBasePaperSize(i, basePaperSize) && MatchesWholesaleLayer(i, layer) && MatchesWholesaleColor(i, color))
                .OrderByDescending(i => i.Quantity)
                .FirstOrDefault();

            if (exactSizeLayerAndColor != null)
            {
                return exactSizeLayerAndColor;
            }

            var exactSizeAndColor = bondItems
                .Where(i => MatchesBasePaperSize(i, basePaperSize) && MatchesWholesaleColor(i, color))
                .OrderByDescending(i => i.Quantity)
                .FirstOrDefault();

            if (exactSizeAndColor != null)
            {
                return exactSizeAndColor;
            }

            var layerAndColor = bondItems
                .Where(i => MatchesWholesaleLayer(i, layer) && MatchesWholesaleColor(i, color))
                .OrderByDescending(i => i.Quantity)
                .FirstOrDefault();

            if (layerAndColor != null)
            {
                return layerAndColor;
            }

            return bondItems
                .Where(i => MatchesWholesaleColor(i, color))
                .OrderByDescending(i => i.Quantity)
                .FirstOrDefault();
        }

        private static Inventory? FindMatchingWholesaleCarbonlessItem(
            List<Inventory> wholesaleItems,
            string basePaperSize,
            string layer,
            string color)
        {
            if (wholesaleItems.Count == 0)
            {
                return null;
            }

            var layerPool = wholesaleItems
                .Where(i => !IsWholesaleInventoryPaper(i, PaperVariantCatalog.BondPaper) &&
                            !IsWholesaleInventoryPaper(i, PaperVariantCatalog.Newsprint))
                .ToList();

            if (layerPool.Count == 0)
            {
                return null;
            }

            var exactSizeLayerAndColor = layerPool
                .Where(i =>
                    MatchesBasePaperSize(i, basePaperSize) &&
                    MatchesWholesaleLayer(i, layer) &&
                    MatchesWholesaleColor(i, color))
                .OrderByDescending(i => i.Quantity)
                .FirstOrDefault();

            if (exactSizeLayerAndColor != null)
            {
                return exactSizeLayerAndColor;
            }

            return layerPool
                .Where(i =>
                    MatchesWholesaleLayer(i, layer) &&
                    MatchesWholesaleColor(i, color))
                .OrderByDescending(i => i.Quantity)
                .FirstOrDefault();
        }

        private static bool TryGetNewsprintSize(string? serviceDetails, out string size)
        {
            size = string.Empty;
            if (string.IsNullOrWhiteSpace(serviceDetails))
            {
                return false;
            }

            try
            {
                using var serviceDoc = JsonDocument.Parse(serviceDetails);
                var root = serviceDoc.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !TryGetStringProperty(root, "WholesaleType", out var wholesaleType) ||
                    !string.Equals(wholesaleType, "Newsprint", StringComparison.OrdinalIgnoreCase) ||
                    !TryGetStringProperty(root, "PaperSize", out var rawSize))
                {
                    return false;
                }

                size = string.Equals(rawSize, "Short", StringComparison.OrdinalIgnoreCase) ? "Short" : "Long";
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static Inventory? FindMatchingWholesaleNewsprintItem(
            List<Inventory> wholesaleItems,
            string size)
        {
            if (wholesaleItems.Count == 0)
            {
                return null;
            }

            var exactMatch = wholesaleItems
                .Where(i =>
                    IsWholesaleInventoryPaper(i, PaperVariantCatalog.Newsprint) &&
                    ((!string.IsNullOrWhiteSpace(i.Size) && string.Equals(i.Size.Trim(), size, StringComparison.OrdinalIgnoreCase)) ||
                     ContainsWordIgnoreCase(i.ItemName, size)))
                .OrderByDescending(i => i.Quantity)
                .FirstOrDefault();

            if (exactMatch != null)
            {
                return exactMatch;
            }

            return wholesaleItems
                .Where(i =>
                    IsWholesaleInventoryPaper(i, PaperVariantCatalog.Newsprint) &&
                    string.IsNullOrWhiteSpace(i.Size) &&
                    !ContainsWordIgnoreCase(i.ItemName, "Short") &&
                    !ContainsWordIgnoreCase(i.ItemName, "Long"))
                .OrderByDescending(i => i.Quantity)
                .FirstOrDefault();
        }

        private static bool TryGetPaperItemId(string? serviceDetails, out int paperItemId)
        {
            paperItemId = 0;
            if (string.IsNullOrWhiteSpace(serviceDetails))
            {
                return false;
            }

            try
            {
                using var serviceDoc = JsonDocument.Parse(serviceDetails);
                return serviceDoc.RootElement.ValueKind == JsonValueKind.Object &&
                       TryGetPositiveIntProperty(serviceDoc.RootElement, "PaperType", allowString: true, out paperItemId);
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static bool TryGetPaperUsage(string? serviceDetails, out int paperItemId, out long paperSheets)
        {
            paperItemId = 0;
            paperSheets = 0;
            if (string.IsNullOrWhiteSpace(serviceDetails))
            {
                return false;
            }

            try
            {
                using var serviceDoc = JsonDocument.Parse(serviceDetails);
                var root = serviceDoc.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !TryGetPositiveIntProperty(root, "PaperType", allowString: true, out paperItemId) ||
                    !TryGetPropertyIgnoreCase(root, "PaperNeeded", out var paperNeeded) ||
                    paperNeeded.ValueKind != JsonValueKind.Number ||
                    !paperNeeded.TryGetInt64(out paperSheets))
                {
                    return false;
                }

                return paperSheets > 0;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static bool IsValidIdempotencyKey(string? key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 64)
            {
                return false;
            }

            foreach (var ch in key)
            {
                if (!char.IsLetterOrDigit(ch) && ch != '-' && ch != '_')
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryGetPropertyIgnoreCase(JsonElement root, string propertyName, out JsonElement value)
        {
            if (root.TryGetProperty(propertyName, out value))
            {
                return true;
            }

            foreach (var prop in root.EnumerateObject())
            {
                if (string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }

            value = default;
            return false;
        }

        private static bool TryGetStringProperty(JsonElement root, string propertyName, out string value)
        {
            value = string.Empty;
            if (!TryGetPropertyIgnoreCase(root, propertyName, out var prop) || prop.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var str = prop.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(str))
            {
                return false;
            }

            value = str;
            return true;
        }

        private static bool TryGetPositiveIntProperty(JsonElement root, string propertyName, bool allowString, out int value)
        {
            value = 0;
            if (!TryGetPropertyIgnoreCase(root, propertyName, out var prop))
            {
                return false;
            }

            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var intVal))
            {
                value = intVal;
                return value >= 1;
            }

            if (allowString && prop.ValueKind == JsonValueKind.String)
            {
                var raw = prop.GetString()?.Trim();
                if (int.TryParse(raw, out var parsedVal))
                {
                    value = parsedVal;
                    return value >= 1;
                }
            }

            return false;
        }

        private static bool IsWholesaleInventoryPaper(Inventory item, string expectedPaperType)
        {
            if (PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(item) != "wholesale")
            {
                return false;
            }

            var normalizedPaperType = PaperVariantCatalog.NormalizeCategoryName(item.PaperType);
            if (string.Equals(normalizedPaperType, expectedPaperType, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var normalizedCategory = PaperVariantCatalog.NormalizeCategoryName(item.CategoryNavigation?.CategoryName ?? item.Category);
            if (string.Equals(normalizedCategory, expectedPaperType, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var keyword = expectedPaperType == PaperVariantCatalog.CarbonlessPaper
                ? "Carbonless"
                : expectedPaperType == PaperVariantCatalog.BondPaper
                    ? "Bond"
                    : "Newsprint";
            return !string.IsNullOrWhiteSpace(item.ItemName) &&
                   item.ItemName.Contains(keyword, StringComparison.OrdinalIgnoreCase);
        }

        private static decimal ResolveWholesaleUnitPrice(List<ServicePrice> activeServicePrices, string optionKey)
        {
            var dbEntry = activeServicePrices.FirstOrDefault(sp =>
                string.Equals(sp.ServiceType, "Wholesale Printing Service", StringComparison.Ordinal) &&
                string.Equals(sp.OptionKey, optionKey, StringComparison.Ordinal));

            if (dbEntry != null && dbEntry.UnitPrice > 0)
            {
                return Math.Round(dbEntry.UnitPrice, 2, MidpointRounding.AwayFromZero);
            }

            return DefaultWholesalePrices.TryGetValue(optionKey, out var defaultPrice)
                ? defaultPrice
                : 0m;
        }

        [HttpGet]
        public JsonResult GetServicePrices()
        {
            try
            {
                var dbPrices = _context.ServicePrices
                    .AsNoTracking()
                    .Where(sp => sp.IsActive)
                    .Select(sp => new
                    {
                        sp.ServiceType,
                        sp.OptionKey,
                        sp.UnitPrice
                    })
                    .ToList();

                var existingWholesaleKeys = new HashSet<string>(
                    dbPrices
                        .Where(p => string.Equals(p.ServiceType, "Wholesale Printing Service", StringComparison.Ordinal))
                        .Select(p => p.OptionKey),
                    StringComparer.Ordinal);

                foreach (var defaultEntry in DefaultWholesalePrices)
                {
                    if (!existingWholesaleKeys.Contains(defaultEntry.Key))
                    {
                        dbPrices.Add(new
                        {
                            ServiceType = "Wholesale Printing Service",
                            OptionKey = defaultEntry.Key,
                            UnitPrice = defaultEntry.Value
                        });
                    }
                }

                return Json(dbPrices);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateWholesalePrices([FromBody] List<ServicePriceUpdateRequest>? updates)
        {
            if (updates == null || updates.Count == 0 ||
                updates.Any(update =>
                    !string.Equals(update.ServiceType, "Wholesale Printing Service", StringComparison.Ordinal) ||
                    !DefaultWholesalePrices.ContainsKey(update.OptionKey) ||
                    update.UnitPrice < 0.01m ||
                    update.UnitPrice > MaxTransactionAmount ||
                    update.UnitPrice != decimal.Round(update.UnitPrice, 2, MidpointRounding.AwayFromZero)))
            {
                return BadRequest(new { success = false, message = "Valid wholesale printing prices of at least ₱0.01 are required." });
            }

            if (updates.Select(u => u.OptionKey).Distinct(StringComparer.Ordinal).Count() != updates.Count)
            {
                return BadRequest(new { success = false, message = "Each wholesale price option can only be updated once." });
            }

            using var transaction = _context.Database.BeginTransaction();
            var existingEntries = _context.ServicePrices
                .Where(sp => sp.ServiceType == "Wholesale Printing Service")
                .ToList();

            var beforeValues = DefaultWholesalePrices.Select(kvp =>
            {
                var existing = existingEntries.FirstOrDefault(e => string.Equals(e.OptionKey, kvp.Key, StringComparison.Ordinal));
                return new
                {
                    ServiceType = "Wholesale Printing Service",
                    OptionKey = kvp.Key,
                    UnitPrice = existing != null ? existing.UnitPrice : kvp.Value
                };
            }).ToList();

            foreach (var update in updates)
            {
                var existing = existingEntries.FirstOrDefault(e => string.Equals(e.OptionKey, update.OptionKey, StringComparison.Ordinal));
                if (existing != null)
                {
                    existing.UnitPrice = update.UnitPrice;
                    existing.IsActive = true;
                }
                else
                {
                    _context.ServicePrices.Add(new ServicePrice
                    {
                        ServiceType = "Wholesale Printing Service",
                        OptionKey = update.OptionKey,
                        UnitPrice = update.UnitPrice,
                        IsActive = true
                    });
                }
            }

            _context.SaveChanges();
            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: User,
                action: "Updated Wholesale Printing Service prices.",
                entityType: "ServicePrice",
                entityId: null,
                beforeValues: beforeValues,
                afterValues: updates.Select(u => new { u.ServiceType, u.OptionKey, u.UnitPrice }).ToList()));
            _context.SaveChanges();
            transaction.Commit();

            return Json(new { success = true, message = "Wholesale printing prices updated successfully." });
        }

        [HttpGet]
        public JsonResult GetWholesalePaperItems(string? wholesaleType = null)
        {
            try
            {
                var targetPaperType = string.Equals(wholesaleType?.Trim(), "Newsprint", StringComparison.OrdinalIgnoreCase)
                    ? PaperVariantCatalog.Newsprint
                    : string.Equals(wholesaleType?.Trim(), "Bond Paper", StringComparison.OrdinalIgnoreCase)
                        ? PaperVariantCatalog.BondPaper
                        : PaperVariantCatalog.CarbonlessPaper;

                var rawItems = _context.Inventory
                    .AsNoTracking()
                    .Include(i => i.CategoryNavigation)
                    .Where(i => i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
                    .OrderBy(i => i.Size)
                    .ThenBy(i => i.Layer)
                    .ThenBy(i => i.Color)
                    .ThenBy(i => i.ItemName)
                    .ToList()
                    .Where(i => IsWholesaleInventoryPaper(i, targetPaperType))
                    .ToList();

                var items = rawItems.Select(i => new
                {
                    itemId = i.ItemID,
                    itemName = PaperVariantCatalog.FormatDisplayName(i),
                    paperType = !string.IsNullOrWhiteSpace(i.PaperType) ? i.PaperType : targetPaperType,
                    size = i.Size ?? string.Empty,
                    layer = i.Layer ?? string.Empty,
                    color = i.Color ?? string.Empty,
                    unitPrice = i.UnitPrice,
                    quantity = i.Quantity
                }).ToList();

                return Json(items);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public IActionResult UpdatePrintingPrices([FromBody] List<ServicePriceUpdateRequest>? updates)
        {
            if (updates == null || updates.Count == 0 ||
                updates.Any(update =>
                    (update.ServiceType != "Printing" && update.ServiceType != "Photocopy") ||
                    !ValidPrintColors.Contains(update.OptionKey) ||
                    update.UnitPrice < 0.01m ||
                    update.UnitPrice > MaxTransactionAmount ||
                    update.UnitPrice != decimal.Round(update.UnitPrice, 2, MidpointRounding.AwayFromZero)))
            {
                return BadRequest(new { success = false, message = "Valid printing and photocopy prices are required." });
            }

            var requestedKeys = updates
                .Select(update => $"{update.ServiceType}\u001f{update.OptionKey}")
                .ToList();
            if (requestedKeys.Distinct(StringComparer.Ordinal).Count() != requestedKeys.Count)
            {
                return BadRequest(new { success = false, message = "Each service coverage price can only be updated once." });
            }

            using var transaction = _context.Database.BeginTransaction();
            var prices = _context.ServicePrices
                .Where(price => price.IsActive &&
                    (price.ServiceType == "Printing" || price.ServiceType == "Photocopy"))
                .ToList();

            if (prices.Count != updates.Count ||
                prices.Any(price => !requestedKeys.Contains($"{price.ServiceType}\u001f{price.OptionKey}", StringComparer.Ordinal)))
            {
                return BadRequest(new { success = false, message = "The existing printing and photocopy price options have changed. Reload and try again." });
            }

            var beforeValues = prices.Select(price => new
            {
                price.ServiceType,
                price.OptionKey,
                price.UnitPrice
            }).ToList();

            foreach (var price in prices)
            {
                var update = updates.Single(item =>
                    item.ServiceType == price.ServiceType &&
                    item.OptionKey == price.OptionKey);
                price.UnitPrice = update.UnitPrice;
            }

            _context.SaveChanges();
            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: User,
                action: "Updated Printing and Photocopy service prices.",
                entityType: "ServicePrice",
                entityId: null,
                beforeValues: beforeValues,
                afterValues: prices.Select(price => new
                {
                    price.ServiceType,
                    price.OptionKey,
                    price.UnitPrice
                }).ToList()));
            _context.SaveChanges();
            transaction.Commit();

            return Json(new { success = true, message = "Printing and photocopy prices updated successfully." });
        }

        public sealed class LaminationItemPriceUpdateRequest
        {
            public int ItemID { get; set; }
            public decimal UnitPrice { get; set; }
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateLaminationPrice([FromBody] List<LaminationItemPriceUpdateRequest>? updates)
        {
            if (updates == null || updates.Count == 0 ||
                updates.Any(update =>
                    update.ItemID <= 0 ||
                    update.UnitPrice < 0.01m ||
                    update.UnitPrice > MaxTransactionAmount ||
                    update.UnitPrice != decimal.Round(update.UnitPrice, 2, MidpointRounding.AwayFromZero)))
            {
                return BadRequest(new { success = false, message = "Valid lamination prices of at least ₱0.01 are required." });
            }

            if (updates.Select(u => u.ItemID).Distinct().Count() != updates.Count)
            {
                return BadRequest(new { success = false, message = "Each lamination item price can only be updated once." });
            }

            var requestedIds = updates.Select(u => u.ItemID).ToList();

            using var transaction = _context.Database.BeginTransaction();
            var items = _context.Inventory
                .Include(i => i.CategoryNavigation)
                .Where(i => requestedIds.Contains(i.ItemID))
                .ToList()
                .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == "lamination")
                .ToList();

            if (items.Count != updates.Count)
            {
                return BadRequest(new { success = false, message = "One or more lamination items could not be found." });
            }

            var beforeValues = items.Select(i => new { i.ItemID, i.ItemName, i.Size, i.UnitPrice }).ToList();

            foreach (var item in items)
            {
                var update = updates.Single(u => u.ItemID == item.ItemID);
                item.UnitPrice = update.UnitPrice;
            }

            _context.SaveChanges();
            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: User,
                action: "Updated Lamination service prices.",
                entityType: "Inventory",
                entityId: null,
                beforeValues: beforeValues,
                afterValues: items.Select(i => new { i.ItemID, i.ItemName, i.Size, i.UnitPrice }).ToList()));
            _context.SaveChanges();
            transaction.Commit();

            return Json(new
            {
                success = true,
                message = "Lamination prices updated successfully."
            });
        }

        [HttpGet]
        public JsonResult GetAllItems()
        {
            try
            {
                var rawItems = _context.Inventory
                    .AsNoTracking()
                    .Include(i => i.CategoryNavigation)
                    .Where(i => i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
                    .OrderBy(i => i.Category)
                    .ThenBy(i => i.Size)
                    .ThenBy(i => i.Layer)
                    .ThenBy(i => i.Color)
                    .ThenBy(i => i.ItemName)
                    .ToList()
                    .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == "retail")
                    .ToList();

                var items = rawItems.Select(i => new
                {
                    i.ItemID,
                    ItemName = PaperVariantCatalog.FormatDisplayName(i),
                    i.Category,
                    i.PaperType,
                    i.Size,
                    i.Layer,
                    i.Color,
                    i.Unit,
                    Variant = PaperVariantCatalog.FormatVariantSummary(i),
                    i.UnitPrice,
                    i.Quantity
                }).ToList();

                return Json(items);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        [HttpGet]
        public JsonResult SearchItem(string term)
        {
            if (string.IsNullOrWhiteSpace(term))
            {
                return Json(new List<object>());
            }

            try
            {
                var normalized = term.Trim();

                var rawItems = _context.Inventory
                    .AsNoTracking()
                    .Include(i => i.CategoryNavigation)
                    .Where(i =>
                        (EF.Functions.Like(i.ItemName, $"%{normalized}%")
                         || (i.Category != null && EF.Functions.Like(i.Category, $"%{normalized}%"))
                         || (i.Size != null && EF.Functions.Like(i.Size, $"%{normalized}%"))
                         || (i.Layer != null && EF.Functions.Like(i.Layer, $"%{normalized}%"))
                         || (i.Color != null && EF.Functions.Like(i.Color, $"%{normalized}%")))
                        // treat null as active and include Low Stock as searchable
                        && (i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
                    )
                    .OrderBy(i => i.Category)
                    .ThenBy(i => i.Size)
                    .ThenBy(i => i.Layer)
                    .ThenBy(i => i.Color)
                    .ThenBy(i => i.ItemName)
                    .ToList()
                    .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == "retail")
                    .ToList();

                var items = rawItems.Select(i => new
                {
                    i.ItemID,
                    ItemName = PaperVariantCatalog.FormatDisplayName(i),
                    i.Category,
                    i.PaperType,
                    i.Size,
                    i.Layer,
                    i.Color,
                    i.Unit,
                    Variant = PaperVariantCatalog.FormatVariantSummary(i),
                    i.UnitPrice,
                    i.Quantity
                }).ToList();

                return Json(items);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        // Get paper items strictly matching the Printing or Photocopy inventory category
        [HttpGet]
        public JsonResult GetPaperItems(string? serviceType = null)
        {
            try
            {
                var targetKey = string.Equals(serviceType?.Trim(), "Photocopy", StringComparison.OrdinalIgnoreCase)
                    ? "photocopy"
                    : "printing";

                var rawPaperItems = _context.Inventory
                    .AsNoTracking()
                    .Include(i => i.CategoryNavigation)
                    .Where(i => i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
                    .OrderBy(i => i.PaperType)
                    .ThenBy(i => i.Size)
                    .ThenBy(i => i.Color)
                    .ThenBy(i => i.ItemName)
                    .ToList()
                    .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == targetKey)
                    .ToList();

                var paperItems = rawPaperItems.Select(i => new
                {
                    itemId = i.ItemID,
                    itemName = PaperVariantCatalog.FormatDisplayName(i),
                    paperType = i.PaperType ?? string.Empty,
                    size = i.Size ?? string.Empty,
                    color = i.Color ?? string.Empty,
                    layer = i.Layer ?? string.Empty,
                    unitPrice = i.UnitPrice,
                    quantity = i.Quantity
                }).ToList();

                return Json(paperItems);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        // Get inventory items strictly assigned to the Lamination category
        [HttpGet]
        public JsonResult GetLaminationItems()
        {
            try
            {
                var rawLaminationItems = _context.Inventory
                    .AsNoTracking()
                    .Include(i => i.CategoryNavigation)
                    .Where(i => i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
                    .OrderBy(i => i.Size)
                    .ThenBy(i => i.ItemName)
                    .ToList()
                    .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == "lamination")
                    .ToList();

                var laminationItems = rawLaminationItems.Select(i => new
                {
                    itemId = i.ItemID,
                    itemName = PaperVariantCatalog.FormatDisplayName(i),
                    size = i.Size ?? string.Empty,
                    color = i.Color ?? string.Empty,
                    unitPrice = i.UnitPrice,
                    quantity = i.Quantity
                }).ToList();

                return Json(laminationItems);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }
    }
}
