using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Models;
using PrintTrack.Services;
using ClosedXML.Excel;
using System.Text;


namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin")]
    public class InventoryController : Controller
    {
        private const int MaxAuditActionLength = 255;
        private const int MaxMovementItemNameLength = 100;

        private readonly ApplicationDBContext _context;

        public InventoryController(ApplicationDBContext context)
        {
            _context = context;
        }

        private bool TryGetCurrentUserId(out int userId)
        {
            var userIdClaim = User.FindFirst("UserId")?.Value;
            return int.TryParse(userIdClaim, out userId);
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value;
            }

            return value.Substring(0, maxLength);
        }

        private List<Category> GetOrderedCategories()
        {
            var categories = _context.Categories.AsNoTracking().ToList();
            return categories
                .OrderBy(c =>
                {
                    var normalized = PaperVariantCatalog.NormalizeCategoryName(c.CategoryName);
                    for (var idx = 0; idx < PaperVariantCatalog.StandardCategories.Count; idx++)
                    {
                        if (string.Equals(PaperVariantCatalog.StandardCategories[idx], normalized, StringComparison.OrdinalIgnoreCase))
                        {
                            return idx;
                        }
                    }
                    return PaperVariantCatalog.StandardCategories.Count;
                })
                .ThenBy(c => c.CategoryName)
                .ToList();
        }

        private void PopulateVariantViewBags()
        {
            ViewBag.Categories = GetOrderedCategories();
            ViewBag.PaperVariantCatalog = PaperVariantCatalog.GetClientCatalogPayload();
            ViewBag.WholesaleCarbonlessCatalog = PaperVariantCatalog.GetWholesaleCarbonlessBookletCatalogPayload();
        }

        private async Task<Inventory?> FindDuplicateVariantAsync(
            int categoryId,
            NormalizedPaperVariant variant,
            int? excludedItemId)
        {
            if (string.IsNullOrWhiteSpace(variant.VariantKey))
            {
                return null;
            }

            var byKey = await _context.Inventory
                .AsNoTracking()
                .FirstOrDefaultAsync(i =>
                    i.VariantKey == variant.VariantKey &&
                    (!excludedItemId.HasValue || i.ItemID != excludedItemId.Value));

            if (byKey != null)
            {
                return byKey;
            }

            var sameCategoryItems = await _context.Inventory
                .AsNoTracking()
                .Where(i =>
                    i.CategoryID == categoryId &&
                    (!excludedItemId.HasValue || i.ItemID != excludedItemId.Value))
                .ToListAsync();

            return sameCategoryItems.FirstOrDefault(existing =>
                string.Equals(
                    PaperVariantCatalog.BuildVariantKey(
                        variant.CategoryName,
                        existing.Size,
                        existing.Layer,
                        existing.Color),
                    variant.VariantKey,
                    StringComparison.OrdinalIgnoreCase));
        }

        private void RecordStockAudit(
            int? itemId,
            int displayItemId,
            string itemDisplayName,
            int userId,
            string changeType,
            int previousQuantity,
            int newQuantity,
            string reason,
            DateTime timestamp,
            object? beforeValues = null,
            object? afterValues = null)
        {
            _context.StockMovements.Add(new StockMovement
            {
                ItemID = itemId,
                ItemName = Truncate(itemDisplayName, MaxMovementItemNameLength),
                UserId = userId,
                SaleID = null,
                ChangeType = changeType,
                PreviousQuantity = previousQuantity,
                NewQuantity = newQuantity,
                QuantityChange = newQuantity - previousQuantity,
                Reason = reason,
                CreatedAt = timestamp
            });

            var actionSummary = changeType switch
            {
                "Create" => $"Created inventory item \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}",
                "Adjustment" => $"Adjusted stock for \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}",
                "Edit" => $"Edited inventory item \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}",
                "Delete" => $"Deleted inventory item \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}",
                _ => $"Updated inventory item \"{itemDisplayName}\" (ID {displayItemId}): qty {previousQuantity} -> {newQuantity}. Reason: {reason}"
            };

            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: User,
                action: Truncate(actionSummary, MaxAuditActionLength),
                entityType: "Inventory",
                entityId: displayItemId.ToString(),
                reason: reason,
                beforeValues: beforeValues,
                afterValues: afterValues,
                timestamp: timestamp,
                explicitUserId: userId));
        }

        public async Task<IActionResult> InventoryItems(string? tab = null)
        {
            var allItems = await _context.Inventory
                .Include(i => i.CategoryNavigation)
                .OrderBy(i => i.Category)
                .ThenBy(i => i.Size)
                .ThenBy(i => i.Layer)
                .ThenBy(i => i.Color)
                .ThenBy(i => i.ItemName)
                .ToListAsync();

            var items = allItems
                .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) != "retail")
                .ToList();

            var migratedWholesaleItems = false;
            foreach (var wholesaleItem in items.Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == "wholesale"))
            {
                var extracted = PaperVariantCatalog.ExtractWholesaleColorAndSizeFromItemName(
                    wholesaleItem.ItemName,
                    wholesaleItem.Size,
                    wholesaleItem.Color);
                if (string.IsNullOrWhiteSpace(wholesaleItem.Size) && !string.IsNullOrWhiteSpace(extracted.Size))
                {
                    wholesaleItem.Size = extracted.Size;
                    migratedWholesaleItems = true;
                }
                if (string.IsNullOrWhiteSpace(wholesaleItem.Color) && !string.IsNullOrWhiteSpace(extracted.Color))
                {
                    wholesaleItem.Color = extracted.Color;
                    migratedWholesaleItems = true;
                }
            }

            if (migratedWholesaleItems)
            {
                await _context.SaveChangesAsync();
            }

            var normalizedTab = (tab ?? "all").Trim().ToLowerInvariant();
            if (normalizedTab is not ("all" or "printing" or "photocopy" or "lamination" or "wholesale"))
            {
                normalizedTab = "all";
            }

            ViewBag.ActiveTab = normalizedTab;
            ViewBag.ItemPrimaryCategoryKeys = items.ToDictionary(
                i => i.ItemID,
                i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i));

            return View("~/Views/Admin/Inventory/InventoryItems.cshtml", items);
        }

        private static string NormalizeInventoryFormCategory(string? category)
        {
            var normalized = (category ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "photocopy" => "photocopy",
                "lamination" => "lamination",
                "wholesale" => "wholesale",
                _ => "printing"
            };
        }

        private List<Category> GetPaperTypeCategories()
        {
            return GetOrderedCategories()
                .Where(c =>
                {
                    var name = PaperVariantCatalog.NormalizeCategoryName(c.CategoryName);
                    return !name.Contains("Lamination", StringComparison.OrdinalIgnoreCase) &&
                           !name.Equals("Retail Products", StringComparison.OrdinalIgnoreCase) &&
                           !name.Equals("Printing", StringComparison.OrdinalIgnoreCase) &&
                           !name.Equals("Photocopy", StringComparison.OrdinalIgnoreCase) &&
                           !name.Equals("Wholesale Printing Service", StringComparison.OrdinalIgnoreCase);
                })
                .ToList();
        }

        private void PopulateCreateFormViewBags(string formCategory, bool isCategoryLocked)
        {
            PopulateVariantViewBags();
            ViewBag.PaperCategories = GetPaperTypeCategories();
            ViewBag.SelectedFormCategory = formCategory;
            ViewBag.IsCategoryLocked = isCategoryLocked;
        }

        private async Task<Category> GetOrCreateSystemCategoryAsync(string categoryName)
        {
            var existing = await _context.Categories
                .FirstOrDefaultAsync(c => c.CategoryName == categoryName);
            if (existing != null)
            {
                return existing;
            }

            var created = new Category { CategoryName = categoryName };
            _context.Categories.Add(created);
            await _context.SaveChangesAsync();
            return created;
        }

        //GET: Inventory/Create
        public IActionResult Create(string? category = null)
        {
            var normalizedParam = (category ?? string.Empty).Trim().ToLowerInvariant();
            var hasExplicitCategory = normalizedParam is "printing" or "photocopy" or "lamination" or "wholesale";
            var formCategory = NormalizeInventoryFormCategory(category);
            PopulateCreateFormViewBags(formCategory, isCategoryLocked: hasExplicitCategory);
            return View("~/Views/Admin/Inventory/Create.cshtml");
        }

        //POST: Inventory/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Inventory item, string? inventoryCategory = null, string? isCategoryLockedFlag = null)
        {
            if (!TryGetCurrentUserId(out var currentUserId))
            {
                return Forbid();
            }

            var formCategory = NormalizeInventoryFormCategory(inventoryCategory);
            var isLocked = string.Equals(isCategoryLockedFlag, "true", StringComparison.OrdinalIgnoreCase);

            Category? category = null;
            NormalizedPaperVariant? normalizedVariant = null;

            if (formCategory == "wholesale")
            {
                var extracted = PaperVariantCatalog.ExtractWholesaleColorAndSizeFromItemName(
                    item.ItemName,
                    item.Size,
                    item.Color);

                category = await GetOrCreateSystemCategoryAsync("Wholesale Printing Service");
                item.ItemName = (item.ItemName ?? string.Empty).Trim();
                item.CategoryID = category.CategoryID;
                item.Category = "Wholesale Printing Service";
                item.PaperType = null;
                item.Size = extracted.Size;
                item.Layer = null;
                item.Color = extracted.Color;
                item.VariantKey = null;
                item.Unit = "Booklet";
                item.UnitPrice = 0m;
                ModelState.Remove(nameof(item.CategoryID));
                ModelState.Remove(nameof(item.Unit));
                ModelState.Remove(nameof(item.UnitPrice));

                normalizedVariant = new NormalizedPaperVariant
                {
                    CategoryName = "Wholesale Printing Service",
                    Size = extracted.Size,
                    Color = extracted.Color,
                    VariantKey = null,
                    VariantSummary = PaperVariantCatalog.FormatVariantSummary(extracted.Size, null, extracted.Color),
                    SuggestedItemName = item.ItemName
                };
            }
            else if (formCategory is "printing" or "photocopy")
            {
                var actualCategoryName = formCategory switch
                {
                    "photocopy" => "Photocopy",
                    _ => "Printing"
                };
                category = await GetOrCreateSystemCategoryAsync(actualCategoryName);
                item.CategoryID = category.CategoryID;
                item.Category = actualCategoryName;
                item.Unit = string.Empty;
                ModelState.Remove(nameof(item.CategoryID));
                ModelState.Remove(nameof(item.Unit));

                var selectedPaperType = PaperVariantCatalog.NormalizeCategoryName(item.PaperType);

                if (string.IsNullOrWhiteSpace(selectedPaperType))
                {
                    ModelState.AddModelError("PaperType", "Please select a type of paper.");
                }
                else
                {
                    var isValidVariant = PaperVariantCatalog.ValidateAndNormalize(
                        selectedPaperType,
                        item.Size,
                        item.Layer,
                        item.Color,
                        out var validated,
                        out var variantErrors);

                    if (!isValidVariant)
                    {
                        foreach (var (field, message) in variantErrors)
                        {
                            ModelState.AddModelError(field, message);
                        }
                    }
                    else
                    {
                        var scopedVariantKey = $"{formCategory}|{validated.VariantKey}";
                        normalizedVariant = new NormalizedPaperVariant
                        {
                            CategoryName = actualCategoryName,
                            Size = validated.Size,
                            Layer = validated.Layer,
                            Color = validated.Color,
                            VariantKey = scopedVariantKey,
                            VariantSummary = validated.VariantSummary,
                            SuggestedItemName = validated.SuggestedItemName
                        };

                        item.PaperType = validated.CategoryName;
                        item.Size = validated.Size;
                        item.Layer = validated.Layer;
                        item.Color = validated.Color;
                        item.VariantKey = scopedVariantKey;

                        if (string.IsNullOrWhiteSpace(item.ItemName) && !string.IsNullOrWhiteSpace(validated.SuggestedItemName))
                        {
                            item.ItemName = validated.SuggestedItemName;
                            ModelState.Remove(nameof(item.ItemName));
                        }
                    }
                }
            }
            else if (formCategory == "lamination")
            {
                // Category is fixed to Lamination; Size is stored; no Unit field
                category = await GetOrCreateSystemCategoryAsync("Lamination");
                item.CategoryID = category.CategoryID;
                item.Category = "Lamination";
                item.PaperType = null;
                item.Size = string.IsNullOrWhiteSpace(item.Size) ? null : item.Size.Trim();
                item.Layer = null;
                item.Color = null;
                item.VariantKey = null;
                item.Unit = string.Empty;
                ModelState.Remove(nameof(item.CategoryID));
                ModelState.Remove(nameof(item.Unit));

                if (string.IsNullOrWhiteSpace(item.Size))
                {
                    ModelState.AddModelError("Size", "Please select or enter a size for Lamination.");
                }

                normalizedVariant = new NormalizedPaperVariant
                {
                    CategoryName = "Lamination",
                    Size = item.Size,
                    VariantKey = null,
                    VariantSummary = item.Size ?? string.Empty,
                    SuggestedItemName = item.ItemName?.Trim() ?? string.Empty
                };
            }
            else
            {
                // Retail Products: same Type of Paper + variant logic as Printing, with Unit fixed to Pack
                category = await GetOrCreateSystemCategoryAsync("Retail Products");
                item.CategoryID = category.CategoryID;
                item.Category = "Retail Products";
                item.Unit = "Pack";
                ModelState.Remove(nameof(item.CategoryID));
                ModelState.Remove(nameof(item.Unit));

                var selectedPaperType = PaperVariantCatalog.NormalizeCategoryName(item.PaperType);
                if (string.IsNullOrWhiteSpace(selectedPaperType))
                {
                    ModelState.AddModelError("PaperType", "Please select a type of paper.");
                }
                else
                {
                    if (!PaperVariantCatalog.ValidateAndNormalize(
                            selectedPaperType,
                            item.Size,
                            item.Layer,
                            item.Color,
                            out var validated,
                            out var variantErrors))
                    {
                        foreach (var (field, message) in variantErrors)
                        {
                            ModelState.AddModelError(field, message);
                        }
                    }
                    else
                    {
                        var scopedVariantKey = $"retail|{validated.VariantKey}";
                        normalizedVariant = new NormalizedPaperVariant
                        {
                            CategoryName = "Retail Products",
                            Size = validated.Size,
                            Layer = validated.Layer,
                            Color = validated.Color,
                            VariantKey = scopedVariantKey,
                            VariantSummary = validated.VariantSummary,
                            SuggestedItemName = validated.SuggestedItemName
                        };

                        item.PaperType = validated.CategoryName;
                        item.Size = validated.Size;
                        item.Layer = validated.Layer;
                        item.Color = validated.Color;
                        item.VariantKey = scopedVariantKey;

                        if (string.IsNullOrWhiteSpace(item.ItemName) && !string.IsNullOrWhiteSpace(validated.SuggestedItemName))
                        {
                            item.ItemName = validated.SuggestedItemName;
                            ModelState.Remove(nameof(item.ItemName));
                        }
                    }
                }
            }

            if (ModelState.IsValid && category != null && normalizedVariant != null)
            {
                var duplicateItem = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: null);
                if (duplicateItem != null)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{duplicateItem.ItemID} - \"{duplicateItem.ItemName}\"). Update the existing variant instead of creating a duplicate.");
                }
            }

            if (ModelState.IsValid && category != null && normalizedVariant != null)
            {
                var now = DateTime.Now;
                item.DateAdded = now;
                item.ItemName = item.ItemName.Trim();

                if (item.ReorderLevel == 0)
                {
                    item.ReorderLevel = CalculateReorderLevel(item.Quantity);
                    item.IsReorderLevelManuallySet = false;
                }
                else
                {
                    item.IsReorderLevelManuallySet = true;
                }

                item.Status = CalculateSTatus(item.Quantity, item.ReorderLevel);

                await using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    var duplicateInTx = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: null);
                    if (duplicateInTx != null)
                    {
                        await transaction.RollbackAsync();
                        ModelState.AddModelError(
                            string.Empty,
                            $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{duplicateInTx.ItemID} - \"{duplicateInTx.ItemName}\"). Update the existing variant instead of creating a duplicate.");
                        PopulateCreateFormViewBags(formCategory, isLocked);
                        return View("~/Views/Admin/Inventory/Create.cshtml", item);
                    }

                    _context.Inventory.Add(item);
                    await _context.SaveChangesAsync();

                    var displayName = PaperVariantCatalog.FormatDisplayName(item);
                    RecordStockAudit(
                        item.ItemID,
                        item.ItemID,
                        displayName,
                        currentUserId,
                        "Create",
                        0,
                        item.Quantity,
                        "Initial stock creation",
                        now,
                        beforeValues: null,
                        afterValues: new
                        {
                            item.ItemName,
                            Variant = PaperVariantCatalog.FormatVariantSummary(item),
                            item.Category,
                            item.PaperType,
                            item.Size,
                            item.Layer,
                            item.Color,
                            item.VariantKey,
                            item.Quantity,
                            item.Unit,
                            item.UnitPrice,
                            item.ReorderLevel,
                            item.Status
                        });

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    TempData["SuccessMessage"] = $"Item \"{displayName}\" has been added successfully.";
                    return RedirectToAction(nameof(InventoryItems), new { tab = formCategory });
                }
                catch (DbUpdateException)
                {
                    await transaction.RollbackAsync();

                    var existingAfterConflict = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: null);
                    if (existingAfterConflict != null)
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{existingAfterConflict.ItemID} - \"{existingAfterConflict.ItemName}\").");
                    }
                    else
                    {
                        ModelState.AddModelError("", "Unable to save the inventory item. Please try again.");
                    }
                }
            }

            PopulateCreateFormViewBags(formCategory, isLocked);
            return View("~/Views/Admin/Inventory/Create.cshtml", item);
        }

        //GET: Inventory/Edit
        public async Task<IActionResult> Edit(int id)
        {
            var item = await _context.Inventory
                .Include(i => i.CategoryNavigation)
                .FirstOrDefaultAsync(i => i.ItemID == id);
    
            if (item == null)
            {
                return NotFound();
            }

            var effectiveCategory = item.CategoryNavigation?.CategoryName ?? item.Category;
            item.Category = PaperVariantCatalog.NormalizeCategoryName(effectiveCategory);

            // Normalize legacy combined Carbonless Paper layer value (e.g., "Top White") for dropdown preselection
            var effectivePaperType = PaperVariantCatalog.NormalizeCategoryName(item.PaperType ?? item.Category);
            if (effectivePaperType == PaperVariantCatalog.CarbonlessPaper &&
                !string.IsNullOrWhiteSpace(item.Layer) &&
                string.IsNullOrWhiteSpace(item.Color))
            {
                var parts = item.Layer.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2)
                {
                    item.Layer = parts[0];
                    item.Color = parts[1];
                }
            }

            PopulateVariantViewBags();
            ViewBag.OriginalQuantity = item.Quantity;
            return View("~/Views/Admin/Inventory/Edit.cshtml", item);
        }

        //POST: Inventory/Edit
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Inventory item, int? originalQuantity)
        {
            if (id != item.ItemID)
            {
                return NotFound();
            }

            if (!TryGetCurrentUserId(out var currentUserId))
            {
                return Forbid();
            }

            if (item.CategoryID <= 0)
            {
                ModelState.AddModelError("CategoryID", "Please select a valid category.");
            }

            Category? category = null;
            if (item.CategoryID > 0)
            {
                category = await _context.Categories.FirstOrDefaultAsync(c => c.CategoryID == item.CategoryID);
                if (category == null)
                {
                    ModelState.AddModelError("CategoryID", "Selected category does not exist.");
                }
            }

            NormalizedPaperVariant? normalizedVariant = null;
            if (category != null)
            {
                var editCategoryKey = PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(category.CategoryName);
                var hasPaperType = !string.IsNullOrWhiteSpace(item.PaperType);
                var ruleTargetName = hasPaperType
                    ? PaperVariantCatalog.NormalizeCategoryName(item.PaperType)
                    : category.CategoryName;
                var isWholesaleCarbonlessEdit = editCategoryKey == "wholesale" &&
                    string.Equals(ruleTargetName, PaperVariantCatalog.CarbonlessPaper, StringComparison.OrdinalIgnoreCase);

                NormalizedPaperVariant validated;
                List<(string Field, string Message)> variantErrors;
                var isValidEditVariant = isWholesaleCarbonlessEdit
                    ? PaperVariantCatalog.ValidateAndNormalizeWholesaleCarbonlessBooklet(
                        item.Size,
                        item.Layer,
                        out validated,
                        out variantErrors)
                    : PaperVariantCatalog.ValidateAndNormalize(
                        ruleTargetName,
                        item.Size,
                        item.Layer,
                        item.Color,
                        out validated,
                        out variantErrors);

                if (!isValidEditVariant)
                {
                    foreach (var (field, message) in variantErrors)
                    {
                        ModelState.AddModelError(field, message);
                    }
                }
                else
                {
                    if (hasPaperType)
                    {
                        var scopedVariantKey = $"{editCategoryKey}|{validated.VariantKey}";
                        normalizedVariant = new NormalizedPaperVariant
                        {
                            CategoryName = category.CategoryName,
                            Size = validated.Size,
                            Layer = validated.Layer,
                            Color = validated.Color,
                            VariantKey = scopedVariantKey,
                            VariantSummary = validated.VariantSummary,
                            SuggestedItemName = validated.SuggestedItemName
                        };
                        item.PaperType = validated.CategoryName;
                    }
                    else if (editCategoryKey == "wholesale")
                    {
                        var extracted = PaperVariantCatalog.ExtractWholesaleColorAndSizeFromItemName(
                            item.ItemName,
                            validated.Size,
                            validated.Color);
                        item.ItemName = (item.ItemName ?? string.Empty).Trim();
                        normalizedVariant = new NormalizedPaperVariant
                        {
                            CategoryName = category.CategoryName,
                            Size = extracted.Size,
                            Layer = validated.Layer,
                            Color = extracted.Color,
                            VariantKey = null,
                            VariantSummary = PaperVariantCatalog.FormatVariantSummary(extracted.Size, validated.Layer, extracted.Color),
                            SuggestedItemName = item.ItemName
                        };
                    }
                    else
                    {
                        normalizedVariant = validated;
                    }

                    // Printing, Photocopy, and Lamination do not use the Unit field; Wholesale does not edit Unit or UnitPrice
                    if (editCategoryKey is "printing" or "photocopy" or "lamination")
                    {
                        item.Unit = string.Empty;
                        ModelState.Remove(nameof(item.Unit));
                    }
                    else if (editCategoryKey == "wholesale")
                    {
                        item.Unit = isWholesaleCarbonlessEdit ? "Booklet" : "Pack";
                        ModelState.Remove(nameof(item.Unit));
                        ModelState.Remove(nameof(item.UnitPrice));
                    }
                    else
                    {
                        item.Unit = "Pack";
                        ModelState.Remove(nameof(item.Unit));
                    }
                }
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Lock the inventory row so concurrent sales and manual edits cannot overwrite each other
                var existingItem = await _context.Inventory
                    .FromSqlRaw("SELECT * FROM `Inventory` WHERE `ItemID` = {0} FOR UPDATE", id)
                    .AsTracking()
                    .FirstOrDefaultAsync();

                if (existingItem == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound();
                }

                // Preserve display-only values if we need to return the view
                item.Category = PaperVariantCatalog.NormalizeCategoryName(category?.CategoryName ?? existingItem.Category);
                item.Status = existingItem.Status;

                // Prevent stale edits from overwriting concurrent stock deductions/changes
                if (originalQuantity.HasValue && existingItem.Quantity != originalQuantity.Value)
                {
                    await transaction.RollbackAsync();
                    ModelState.AddModelError(string.Empty,
                        $"Stock quantity changed while you were editing (current quantity is {existingItem.Quantity}). Please review and resubmit.");
                    item.Quantity = existingItem.Quantity;
                    PopulateVariantViewBags();
                    ViewBag.OriginalQuantity = existingItem.Quantity;
                    return View("~/Views/Admin/Inventory/Edit.cshtml", item);
                }

                var previousQuantity = existingItem.Quantity;
                var previousReorderLevel = existingItem.ReorderLevel;
                var previousStatus = existingItem.Status;
                var quantityChanged = item.Quantity != previousQuantity;

                if (ModelState.IsValid && category != null && normalizedVariant != null)
                {
                    var duplicateItem = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: existingItem.ItemID);
                    if (duplicateItem != null)
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{duplicateItem.ItemID} - \"{duplicateItem.ItemName}\").");
                    }
                }

                if (!ModelState.IsValid || category == null || normalizedVariant == null)
                {
                    await transaction.RollbackAsync();
                    PopulateVariantViewBags();
                    ViewBag.OriginalQuantity = existingItem.Quantity;
                    return View("~/Views/Admin/Inventory/Edit.cshtml", item);
                }

                var beforeValues = new
                {
                    existingItem.ItemName,
                    Variant = PaperVariantCatalog.FormatVariantSummary(existingItem),
                    existingItem.Category,
                    existingItem.Size,
                    existingItem.Layer,
                    existingItem.Color,
                    existingItem.VariantKey,
                    existingItem.Quantity,
                    existingItem.Unit,
                    existingItem.UnitPrice,
                    existingItem.ReorderLevel,
                    existingItem.IsReorderLevelManuallySet,
                    existingItem.Status
                };

                existingItem.ItemName = item.ItemName.Trim();
                existingItem.CategoryID = item.CategoryID;
                existingItem.Category = normalizedVariant.CategoryName;
                if (!string.IsNullOrWhiteSpace(item.PaperType))
                {
                    existingItem.PaperType = item.PaperType;
                }
                var isWholesaleCategory = PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(category.CategoryName) == "wholesale";
                var hasPaperTypeOnEdit = !string.IsNullOrWhiteSpace(item.PaperType);
                existingItem.Size = (isWholesaleCategory && !hasPaperTypeOnEdit)
                    ? (normalizedVariant.Size ?? existingItem.Size)
                    : normalizedVariant.Size;
                existingItem.Color = (isWholesaleCategory && !hasPaperTypeOnEdit)
                    ? (normalizedVariant.Color ?? existingItem.Color)
                    : normalizedVariant.Color;
                existingItem.Layer = normalizedVariant.Layer;
                existingItem.VariantKey = normalizedVariant.VariantKey;
                existingItem.Quantity = item.Quantity;
                if (!isWholesaleCategory)
                {
                    existingItem.Unit = item.Unit;
                    existingItem.UnitPrice = item.UnitPrice;
                }
                existingItem.IsReorderLevelManuallySet = item.IsReorderLevelManuallySet;

                if (!existingItem.IsReorderLevelManuallySet)
                {
                    existingItem.ReorderLevel = CalculateReorderLevel(existingItem.Quantity);
                }
                else
                {
                    existingItem.ReorderLevel = item.ReorderLevel;
                }

                existingItem.Status = CalculateSTatus(existingItem.Quantity, existingItem.ReorderLevel);

                var afterValues = new
                {
                    existingItem.ItemName,
                    Variant = PaperVariantCatalog.FormatVariantSummary(existingItem),
                    existingItem.Category,
                    existingItem.Size,
                    existingItem.Layer,
                    existingItem.Color,
                    existingItem.VariantKey,
                    existingItem.Quantity,
                    existingItem.Unit,
                    existingItem.UnitPrice,
                    existingItem.ReorderLevel,
                    existingItem.IsReorderLevelManuallySet,
                    existingItem.Status
                };

                var stockSettingsChanged = existingItem.ReorderLevel != previousReorderLevel ||
                                           !string.Equals(existingItem.Status, previousStatus, StringComparison.Ordinal);
                var displayName = PaperVariantCatalog.FormatDisplayName(existingItem);

                if (quantityChanged)
                {
                    RecordStockAudit(
                        existingItem.ItemID,
                        existingItem.ItemID,
                        displayName,
                        currentUserId,
                        "Adjustment",
                        previousQuantity,
                        existingItem.Quantity,
                        "Manual stock adjustment",
                        DateTime.Now,
                        beforeValues,
                        afterValues);
                }
                else if (stockSettingsChanged)
                {
                    RecordStockAudit(
                        existingItem.ItemID,
                        existingItem.ItemID,
                        displayName,
                        currentUserId,
                        "Edit",
                        previousQuantity,
                        existingItem.Quantity,
                        "Inventory edit affecting stock settings",
                        DateTime.Now,
                        beforeValues,
                        afterValues);
                }
                else
                {
                    _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                        actor: User,
                        action: $"Updated inventory item \"{displayName}\" (ID {existingItem.ItemID}).",
                        entityType: "Inventory",
                        entityId: existingItem.ItemID.ToString(),
                        reason: "Inventory details updated",
                        beforeValues: beforeValues,
                        afterValues: afterValues,
                        timestamp: DateTime.Now,
                        explicitUserId: currentUserId));
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return RedirectToAction(nameof(InventoryItems));
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError("", "Stock was modified by another transaction. Please reload and try again.");
                PopulateVariantViewBags();
                ViewBag.OriginalQuantity = originalQuantity ?? item.Quantity;
                return View("~/Views/Admin/Inventory/Edit.cshtml", item);
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                if (normalizedVariant != null)
                {
                    var conflictItem = await FindDuplicateVariantAsync(item.CategoryID, normalizedVariant, excludedItemId: item.ItemID);
                    if (conflictItem != null)
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            $"Duplicate paper variant: {normalizedVariant.SuggestedItemName} already exists (Item #{conflictItem.ItemID} - \"{conflictItem.ItemName}\").");
                    }
                    else
                    {
                        ModelState.AddModelError("", "Unable to save changes. Please verify your entries and try again.");
                    }
                }
                else
                {
                    ModelState.AddModelError("", "Unable to save changes. Please verify your entries and try again.");
                }

                PopulateVariantViewBags();
                ViewBag.OriginalQuantity = originalQuantity ?? item.Quantity;
                return View("~/Views/Admin/Inventory/Edit.cshtml", item);
            }
        }

        //GET: Inventory/Delete
        public async Task<IActionResult> Delete(int id)
        {
            var item = await _context.Inventory.FindAsync(id);

            if (item == null)
            {
                return NotFound();
            }

            return View("~/Views/Admin/Inventory/Delete.cshtml", item);
        }

        //POST: Inventory/Delete
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            if (!TryGetCurrentUserId(out var currentUserId))
            {
                return Forbid();
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var item = await _context.Inventory
                    .FromSqlRaw("SELECT * FROM `Inventory` WHERE `ItemID` = {0} FOR UPDATE", id)
                    .AsTracking()
                    .FirstOrDefaultAsync();

                if (item != null)
                {
                    var displayName = PaperVariantCatalog.FormatDisplayName(item);
                    var beforeValues = new
                    {
                        item.ItemName,
                        Variant = PaperVariantCatalog.FormatVariantSummary(item),
                        item.Category,
                        item.Size,
                        item.Layer,
                        item.Color,
                        item.VariantKey,
                        item.Quantity,
                        item.Unit,
                        item.UnitPrice,
                        item.ReorderLevel,
                        item.Status
                    };

                    // Record deletion audit before removing the item (ItemID is null because the item is being deleted;
                    // ItemName preserves the affected variant identity and existing movements retain history via SetNull).
                    RecordStockAudit(
                        null,
                        item.ItemID,
                        displayName,
                        currentUserId,
                        "Delete",
                        item.Quantity,
                        0,
                        "Inventory item deleted",
                        DateTime.Now,
                        beforeValues,
                        new { Deleted = true });

                    _context.Inventory.Remove(item);
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                    TempData["SuccessMessage"] = $"Item \"{displayName}\" has been deleted successfully.";
                }
                else
                {
                    await transaction.RollbackAsync();
                }
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = "Unable to delete this inventory item because it is referenced by other records or was modified concurrently.";
            }

            return RedirectToAction(nameof(InventoryItems));
        }


        [HttpGet]
        public JsonResult GetWholesalePriceCard()
        {
            var dbPrices = _context.ServicePrices
                .AsNoTracking()
                .Where(sp => sp.IsActive && sp.ServiceType == "Wholesale Printing Service")
                .ToDictionary(sp => sp.OptionKey, sp => sp.UnitPrice, StringComparer.Ordinal);

            var result = PaperVariantCatalog.DefaultWholesaleServicePrices
                .Select(kvp => new
                {
                    serviceType = "Wholesale Printing Service",
                    optionKey = kvp.Key,
                    unitPrice = dbPrices.TryGetValue(kvp.Key, out var dbPrice) && dbPrice > 0 ? dbPrice : kvp.Value
                })
                .ToList();

            return Json(result);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateWholesalePriceCard([FromBody] List<ServicePriceUpdateRequest>? updates)
        {
            const decimal maxPrice = 999999.99m;
            if (updates == null || updates.Count == 0 ||
                updates.Any(update =>
                    !string.Equals(update.ServiceType, "Wholesale Printing Service", StringComparison.Ordinal) ||
                    !PaperVariantCatalog.DefaultWholesaleServicePrices.ContainsKey(update.OptionKey) ||
                    update.UnitPrice < 0.01m ||
                    update.UnitPrice > maxPrice ||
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

            var beforeValues = PaperVariantCatalog.DefaultWholesaleServicePrices.Select(kvp =>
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
                action: "Updated Wholesale Printing Service price card.",
                entityType: "ServicePrice",
                entityId: null,
                beforeValues: beforeValues,
                afterValues: updates.Select(u => new { u.ServiceType, u.OptionKey, u.UnitPrice }).ToList()));
            _context.SaveChanges();
            transaction.Commit();

            return Json(new { success = true, message = "Wholesale price card updated successfully." });
        }

        [HttpGet]
        public JsonResult GetServicePriceCard(string serviceType)
        {
            var normalized = (serviceType ?? string.Empty).Trim();
            if (!string.Equals(normalized, "Printing", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(normalized, "Photocopy", StringComparison.OrdinalIgnoreCase))
            {
                return Json(Array.Empty<object>());
            }

            var canonicalType = string.Equals(normalized, "Photocopy", StringComparison.OrdinalIgnoreCase)
                ? "Photocopy"
                : "Printing";

            var optionOrder = new[]
            {
                "Black & White",
                "Colored - Low",
                "Colored - Medium",
                "Colored - Full"
            };

            var prices = _context.ServicePrices
                .AsNoTracking()
                .Where(sp => sp.IsActive && sp.ServiceType == canonicalType)
                .ToList()
                .OrderBy(sp =>
                {
                    var idx = Array.IndexOf(optionOrder, sp.OptionKey);
                    return idx >= 0 ? idx : optionOrder.Length;
                })
                .Select(sp => new
                {
                    serviceType = sp.ServiceType,
                    optionKey = sp.OptionKey,
                    unitPrice = sp.UnitPrice
                })
                .ToList();

            return Json(prices);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateServicePriceCard([FromBody] List<ServicePriceUpdateRequest>? updates)
        {
            const decimal maxPrice = 999999.99m;
            var validOptions = new HashSet<string>(StringComparer.Ordinal)
            {
                "Black & White",
                "Colored - Low",
                "Colored - Medium",
                "Colored - Full"
            };

            if (updates == null || updates.Count == 0 ||
                updates.Any(update =>
                    (update.ServiceType != "Printing" && update.ServiceType != "Photocopy") ||
                    !validOptions.Contains(update.OptionKey) ||
                    update.UnitPrice < 0.01m ||
                    update.UnitPrice > maxPrice ||
                    update.UnitPrice != decimal.Round(update.UnitPrice, 2, MidpointRounding.AwayFromZero)))
            {
                return BadRequest(new { success = false, message = "Valid service prices of at least ₱0.01 are required." });
            }

            var targetServiceTypes = updates.Select(u => u.ServiceType).Distinct(StringComparer.Ordinal).ToList();
            if (targetServiceTypes.Count != 1)
            {
                return BadRequest(new { success = false, message = "All updates must belong to the same service type." });
            }

            var targetServiceType = targetServiceTypes[0];
            if (updates.Select(u => u.OptionKey).Distinct(StringComparer.Ordinal).Count() != updates.Count)
            {
                return BadRequest(new { success = false, message = "Each coverage option can only be updated once." });
            }

            using var transaction = _context.Database.BeginTransaction();
            var existingPrices = _context.ServicePrices
                .Where(sp => sp.IsActive && sp.ServiceType == targetServiceType)
                .ToList();

            var beforeValues = existingPrices.Select(p => new
            {
                p.ServiceType,
                p.OptionKey,
                p.UnitPrice
            }).ToList();

            foreach (var update in updates)
            {
                var existing = existingPrices.FirstOrDefault(p =>
                    string.Equals(p.OptionKey, update.OptionKey, StringComparison.Ordinal));
                if (existing != null)
                {
                    existing.UnitPrice = update.UnitPrice;
                    existing.IsActive = true;
                }
                else
                {
                    _context.ServicePrices.Add(new ServicePrice
                    {
                        ServiceType = targetServiceType,
                        OptionKey = update.OptionKey,
                        UnitPrice = update.UnitPrice,
                        IsActive = true
                    });
                }
            }

            _context.SaveChanges();
            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: User,
                action: $"Updated {targetServiceType} price card.",
                entityType: "ServicePrice",
                entityId: null,
                beforeValues: beforeValues,
                afterValues: updates.Select(u => new { u.ServiceType, u.OptionKey, u.UnitPrice }).ToList()));
            _context.SaveChanges();
            transaction.Commit();

            return Json(new { success = true, message = $"{targetServiceType} price card updated successfully." });
        }

        public sealed class LaminationPriceCardUpdateRequest
        {
            public int ItemID { get; set; }
            public decimal UnitPrice { get; set; }
        }

        [HttpGet]
        public JsonResult GetLaminationPriceCard()
        {
            var items = _context.Inventory
                .AsNoTracking()
                .Include(i => i.CategoryNavigation)
                .OrderBy(i => i.ItemName)
                .ThenBy(i => i.Size)
                .ToList()
                .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == "lamination")
                .Select(i => new
                {
                    itemId = i.ItemID,
                    itemName = i.ItemName,
                    size = i.Size ?? "-",
                    unitPrice = i.UnitPrice
                })
                .ToList();

            return Json(items);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateLaminationPriceCard([FromBody] List<LaminationPriceCardUpdateRequest>? updates)
        {
            const decimal maxPrice = 999999.99m;
            if (updates == null || updates.Count == 0 ||
                updates.Any(update =>
                    update.ItemID <= 0 ||
                    update.UnitPrice < 0.01m ||
                    update.UnitPrice > maxPrice ||
                    update.UnitPrice != decimal.Round(update.UnitPrice, 2, MidpointRounding.AwayFromZero)))
            {
                return BadRequest(new { success = false, message = "Valid lamination prices of at least ₱0.01 are required." });
            }

            if (updates.Select(u => u.ItemID).Distinct().Count() != updates.Count)
            {
                return BadRequest(new { success = false, message = "Each lamination item can only be updated once." });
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
                action: "Updated Lamination price card.",
                entityType: "Inventory",
                entityId: null,
                beforeValues: beforeValues,
                afterValues: items.Select(i => new { i.ItemID, i.ItemName, i.Size, i.UnitPrice }).ToList()));
            _context.SaveChanges();
            transaction.Commit();

            return Json(new { success = true, message = "Lamination price card updated successfully." });
        }

        private int CalculateReorderLevel(int quantity)
        {
            return (int)Math.Ceiling(quantity * 0.20);
        }

        public string CalculateSTatus(int quantity, int reorderLevel)
        {
            if (quantity == 0)
            {
                return "Out of Stock";
            }
            else if (quantity <= reorderLevel)
            {
                return "Low Stock";
            }
            else
            {
                return "Active";
            }

        }

        private async Task<List<Inventory>> GetFilteredInventoryForExportAsync(string? status, string? category)
        {
            var query = _context.Inventory
                .AsNoTracking()
                .Include(i => i.CategoryNavigation)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(i => i.Status == status);
            }

            var items = await query
                .OrderBy(i => i.Category)
                .ThenBy(i => i.Size)
                .ThenBy(i => i.Layer)
                .ThenBy(i => i.Color)
                .ThenBy(i => i.ItemName)
                .ToListAsync();

            if (PaperVariantCatalog.TryParseReportCategoryKey(category, out var targetKey))
            {
                items = items
                    .Where(i => PaperVariantCatalog.ResolvePrimaryInventoryCategoryKey(i) == targetKey)
                    .ToList();
            }

            return items;
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryToExcel(string? status = null, string? category = null)
        {
            var inventoryItems = await GetFilteredInventoryForExportAsync(status, category);
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("Inventory");
                worksheet.Cell(1, 1).Value = "Item ID";
                worksheet.Cell(1, 2).Value = "Item Name";
                worksheet.Cell(1, 3).Value = "Category";
                worksheet.Cell(1, 4).Value = "Size";
                worksheet.Cell(1, 5).Value = "Layer";
                worksheet.Cell(1, 6).Value = "Color";
                worksheet.Cell(1, 7).Value = "Quantity";
                worksheet.Cell(1, 8).Value = "Unit";
                worksheet.Cell(1, 9).Value = "Unit Price";
                worksheet.Cell(1, 10).Value = "Reorder Level";
                worksheet.Cell(1, 11).Value = "Status";
                worksheet.Cell(1, 12).Value = "Date Added";
                for (int i = 0; i < inventoryItems.Count; i++)
                {
                    var item = inventoryItems[i];
                    var categoryLabel = PaperVariantCatalog.ResolvePrimaryInventoryCategoryLabel(item);
                    var unitDisplay = string.Equals(categoryLabel, "Retail Products", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.Unit)
                        ? item.Unit
                        : "-";

                    worksheet.Cell(i + 2, 1).Value = item.ItemID;
                    worksheet.Cell(i + 2, 2).Value = item.ItemName;
                    worksheet.Cell(i + 2, 3).Value = categoryLabel;
                    worksheet.Cell(i + 2, 4).Value = item.Size ?? "N/A";
                    worksheet.Cell(i + 2, 5).Value = item.Layer ?? "N/A";
                    worksheet.Cell(i + 2, 6).Value = item.Color ?? "N/A";
                    worksheet.Cell(i + 2, 7).Value = item.Quantity;
                    worksheet.Cell(i + 2, 8).Value = unitDisplay;
                    worksheet.Cell(i + 2, 9).Value = item.UnitPrice;
                    worksheet.Cell(i + 2, 10).Value = item.ReorderLevel;
                    worksheet.Cell(i + 2, 11).Value = item.Status ?? "N/A";
                    worksheet.Cell(i + 2, 12).Value = item.DateAdded.ToString("yyyy-MM-dd HH:mm:ss");
                }
                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    var contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                    var fileName = $"Inventory_{DateTime.Now:yyyyMMddHHmmss}.xlsx";
                    return File(stream.ToArray(), contentType, fileName);
                }
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryToCsv(string? status = null, string? category = null)
        {
            var inventoryItems = await GetFilteredInventoryForExportAsync(status, category);
            var csv = new StringBuilder();
            
            csv.AppendLine("Item ID,Item Name,Category,Size,Layer,Color,Quantity,Unit,Unit Price,Reorder Level,Status,Date Added");
            
            foreach (var item in inventoryItems)
            {
                var categoryLabel = PaperVariantCatalog.ResolvePrimaryInventoryCategoryLabel(item);
                var unitDisplay = string.Equals(categoryLabel, "Retail Products", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.Unit)
                    ? item.Unit
                    : "-";
                csv.AppendLine($"\"{item.ItemID}\",\"{item.ItemName}\",\"{categoryLabel}\",\"{item.Size ?? "N/A"}\",\"{item.Layer ?? "N/A"}\",\"{item.Color ?? "N/A"}\",\"{item.Quantity}\",\"{unitDisplay}\",\"{item.UnitPrice}\",\"{item.ReorderLevel}\",\"{item.Status ?? "N/A"}\",\"{item.DateAdded:yyyy-MM-dd HH:mm:ss}\"");
            }

            var bytes = Encoding.UTF8.GetBytes(csv.ToString());
            return File(bytes, "text/csv", $"Inventory_{DateTime.Now:yyyyMMddHHmmss}.csv");
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryToPdf(string? status = null, string? category = null)
        {
            var inventoryItems = await GetFilteredInventoryForExportAsync(status, category);

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Admin/InventoryReportPDF.cshtml", inventoryItems)
            {
                FileName = $"InventoryReport_{DateTime.Now:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(20, 20, 40, 20),
                CustomSwitches = "--footer-center \"Page [page] of [topage]\" --footer-font-size \"10\" --footer-spacing 5 --footer-line"
            };
        }
    }
}
