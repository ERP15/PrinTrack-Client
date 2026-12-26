using PrintTrack.Models;

namespace PrintTrack.Services
{
    public sealed class PaperCategoryRule
    {
        public string CategoryName { get; init; } = string.Empty;
        public IReadOnlyList<string> Sizes { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> Layers { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> Colors { get; init; } = Array.Empty<string>();
        public IReadOnlyDictionary<string, IReadOnlyList<string>> LayerColors { get; init; } =
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        // Optional: Size -> fixed Unit (e.g. Lamination Film: ID Size/A4 -> Pack, Roll -> Roll)
        public IReadOnlyDictionary<string, string> SizeUnits { get; init; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public bool RequiresSize => Sizes.Count > 0;
        public bool RequiresLayer => Layers.Count > 0;
        public bool RequiresColor => Colors.Count > 0 || LayerColors.Count > 0;
    }

    public sealed class NormalizedPaperVariant
    {
        public string CategoryName { get; init; } = string.Empty;
        public string? Size { get; init; }
        public string? Layer { get; init; }
        public string? Color { get; init; }
        public string? VariantKey { get; init; }
        public string VariantSummary { get; init; } = string.Empty;
        public string SuggestedItemName { get; init; } = string.Empty;
    }

    public static class PaperVariantCatalog
    {
        public const string BondPaper = "Bond Paper";
        public const string CarbonlessPaper = "Carbonless Paper";
        public const string CopyPaper70Gsm = "Copy Paper \u2013 70 GSM";
        public const string Newsprint = "Newsprint";
        public const string LaminationFilm = "Lamination Film";

        private static readonly string[] BondColors = { "White", "Yellow", "Blue", "Green", "Pink" };
        private static readonly string[] CarbonlessTopColors = { "White" };
        private static readonly string[] CarbonlessMiddleBottomColors = { "Yellow", "Blue", "Green", "Pink" };
        private static readonly string[] CarbonlessLayers = { "Top", "Middle", "Bottom" };

        private static readonly IReadOnlyDictionary<string, PaperCategoryRule> RulesByCanonicalName =
            new Dictionary<string, PaperCategoryRule>(StringComparer.OrdinalIgnoreCase)
            {
                [BondPaper] = new PaperCategoryRule
                {
                    CategoryName = BondPaper,
                    Sizes = new[] { "Short", "Long" },
                    Colors = BondColors
                },
                [CarbonlessPaper] = new PaperCategoryRule
                {
                    CategoryName = CarbonlessPaper,
                    Sizes = new[] { "Short", "Long" },
                    Layers = CarbonlessLayers,
                    LayerColors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["Top"] = CarbonlessTopColors,
                        ["Middle"] = CarbonlessMiddleBottomColors,
                        ["Bottom"] = CarbonlessMiddleBottomColors
                    }
                },
                [CopyPaper70Gsm] = new PaperCategoryRule
                {
                    CategoryName = CopyPaper70Gsm,
                    Sizes = new[] { "Short", "A4", "Long" }
                },
                [Newsprint] = new PaperCategoryRule
                {
                    CategoryName = Newsprint,
                    Sizes = new[] { "Short", "Long" }
                },
                [LaminationFilm] = new PaperCategoryRule
                {
                    CategoryName = LaminationFilm,
                    Sizes = new[] { "ID Size", "A4", "Roll" },
                    SizeUnits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["ID Size"] = "Pack",
                        ["A4"] = "Pack",
                        ["Roll"] = "Roll"
                    }
                }
            };

        public static IReadOnlyList<string> StandardCategories { get; } = new[]
        {
            BondPaper,
            CarbonlessPaper,
            CopyPaper70Gsm,
            Newsprint,
            LaminationFilm
        };

        public static string NormalizeCategoryName(string? categoryName)
        {
            var trimmed = categoryName?.Trim() ?? string.Empty;
            if (trimmed.Equals("Copy Paper", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Copy Paper - 70 GSM", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals(CopyPaper70Gsm, StringComparison.OrdinalIgnoreCase))
            {
                return CopyPaper70Gsm;
            }

            if (trimmed.Equals(BondPaper, StringComparison.OrdinalIgnoreCase))
            {
                return BondPaper;
            }

            if (trimmed.Equals(CarbonlessPaper, StringComparison.OrdinalIgnoreCase))
            {
                return CarbonlessPaper;
            }

            if (trimmed.Equals(Newsprint, StringComparison.OrdinalIgnoreCase))
            {
                return Newsprint;
            }

            if (trimmed.Equals(LaminationFilm, StringComparison.OrdinalIgnoreCase))
            {
                return LaminationFilm;
            }

            return trimmed;
        }

        /// <summary>
        /// Returns the fixed unit for a category/size pair when the category defines one
        /// (e.g. Lamination Film: ID Size/A4 -> Pack, Roll -> Roll).
        /// </summary>
        public static bool TryGetFixedUnit(string? categoryName, string? size, out string unit)
        {
            unit = string.Empty;
            if (string.IsNullOrWhiteSpace(size) ||
                !TryGetRule(categoryName, out var rule) ||
                rule == null ||
                !rule.SizeUnits.TryGetValue(size.Trim(), out var fixedUnit))
            {
                return false;
            }

            unit = fixedUnit;
            return true;
        }

        public static bool TryGetRule(string? categoryName, out PaperCategoryRule? rule)
        {
            var canonical = NormalizeCategoryName(categoryName);
            return RulesByCanonicalName.TryGetValue(canonical, out rule);
        }

        public static object GetClientCatalogPayload()
        {
            var payload = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            foreach (var rule in RulesByCanonicalName.Values)
            {
                var entry = new
                {
                    categoryName = rule.CategoryName,
                    sizes = rule.Sizes,
                    layers = rule.Layers,
                    colors = rule.Colors,
                    layerColors = rule.LayerColors,
                    sizeUnits = rule.SizeUnits,
                    requiresSize = rule.RequiresSize,
                    requiresLayer = rule.RequiresLayer,
                    requiresColor = rule.RequiresColor
                };

                payload[rule.CategoryName] = entry;

                // Provide aliases for legacy Copy Paper naming if database has not been renamed yet
                if (rule.CategoryName == CopyPaper70Gsm)
                {
                    payload["Copy Paper"] = entry;
                    payload["Copy Paper - 70 GSM"] = entry;
                }
            }

            return payload;
        }

        public static bool ValidateAndNormalize(
            string? categoryName,
            string? rawSize,
            string? rawLayer,
            string? rawColor,
            out NormalizedPaperVariant normalized,
            out List<(string Field, string Message)> errors)
        {
            errors = new List<(string Field, string Message)>();
            var canonicalCategory = NormalizeCategoryName(categoryName);

            var sizeInput = rawSize?.Trim();
            var layerInput = rawLayer?.Trim();
            var colorInput = rawColor?.Trim();

            // Support legacy combined Carbonless layer values like "Top White" or "Middle Yellow"
            if (canonicalCategory == CarbonlessPaper &&
                !string.IsNullOrWhiteSpace(layerInput) &&
                string.IsNullOrWhiteSpace(colorInput))
            {
                var parts = layerInput.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2)
                {
                    layerInput = parts[0];
                    colorInput = parts[1];
                }
            }

            if (!RulesByCanonicalName.TryGetValue(canonicalCategory, out var rule))
            {
                var genericSummary = FormatVariantSummary(sizeInput, layerInput, colorInput);
                normalized = new NormalizedPaperVariant
                {
                    CategoryName = canonicalCategory,
                    Size = string.IsNullOrWhiteSpace(sizeInput) ? null : sizeInput,
                    Layer = string.IsNullOrWhiteSpace(layerInput) ? null : layerInput,
                    Color = string.IsNullOrWhiteSpace(colorInput) ? null : colorInput,
                    VariantKey = BuildVariantKey(canonicalCategory, sizeInput, layerInput, colorInput),
                    VariantSummary = genericSummary,
                    SuggestedItemName = BuildSuggestedItemName(canonicalCategory, sizeInput, layerInput, colorInput)
                };
                return true;
            }

            string? matchedSize = null;
            if (rule.RequiresSize)
            {
                matchedSize = rule.Sizes.FirstOrDefault(s => s.Equals(sizeInput, StringComparison.OrdinalIgnoreCase));
                if (matchedSize == null)
                {
                    errors.Add(("Size", $"Please select a valid size for {rule.CategoryName} ({string.Join(", ", rule.Sizes)})."));
                }
            }

            string? matchedLayer = null;
            if (rule.RequiresLayer)
            {
                matchedLayer = rule.Layers.FirstOrDefault(l => l.Equals(layerInput, StringComparison.OrdinalIgnoreCase));
                if (matchedLayer == null)
                {
                    errors.Add(("Layer", $"Please select a valid layer for {rule.CategoryName} ({string.Join(", ", rule.Layers)})."));
                }
            }

            string? matchedColor = null;
            if (rule.LayerColors.Count > 0)
            {
                if (matchedLayer != null && rule.LayerColors.TryGetValue(matchedLayer, out var allowedLayerColors))
                {
                    matchedColor = allowedLayerColors.FirstOrDefault(c => c.Equals(colorInput, StringComparison.OrdinalIgnoreCase));
                    if (matchedColor == null)
                    {
                        errors.Add(("Color", $"Please select a valid color for {rule.CategoryName} ({matchedLayer} layer: {string.Join(", ", allowedLayerColors)})."));
                    }
                }
                else if (string.IsNullOrWhiteSpace(colorInput))
                {
                    errors.Add(("Color", $"Please select a color for {rule.CategoryName}."));
                }
            }
            else if (rule.Colors.Count > 0)
            {
                matchedColor = rule.Colors.FirstOrDefault(c => c.Equals(colorInput, StringComparison.OrdinalIgnoreCase));
                if (matchedColor == null)
                {
                    errors.Add(("Color", $"Please select a valid color for {rule.CategoryName} ({string.Join(", ", rule.Colors)})."));
                }
            }

            var variantSummary = FormatVariantSummary(matchedSize, matchedLayer, matchedColor);
            var variantKey = errors.Count == 0
                ? BuildVariantKey(rule.CategoryName, matchedSize, matchedLayer, matchedColor)
                : null;

            normalized = new NormalizedPaperVariant
            {
                CategoryName = rule.CategoryName,
                Size = matchedSize,
                Layer = matchedLayer,
                Color = matchedColor,
                VariantKey = variantKey,
                VariantSummary = variantSummary,
                SuggestedItemName = BuildSuggestedItemName(rule.CategoryName, matchedSize, matchedLayer, matchedColor)
            };

            return errors.Count == 0;
        }

        public static string BuildVariantKey(string categoryName, string? size, string? layer, string? color)
        {
            var canonicalCategory = NormalizeCategoryName(categoryName).ToLowerInvariant();
            var normalizedSize = (size ?? string.Empty).Trim().ToLowerInvariant();
            var normalizedLayer = (layer ?? string.Empty).Trim().ToLowerInvariant();
            var normalizedColor = (color ?? string.Empty).Trim().ToLowerInvariant();
            return $"{canonicalCategory}|{normalizedSize}|{normalizedLayer}|{normalizedColor}";
        }

        public static IReadOnlyList<string> ReportCategories { get; } = new[]
        {
            "Retail Products",
            "Printing",
            "Photocopy",
            "Lamination",
            "Wholesale Printing Service"
        };

        public static string ResolvePrimaryInventoryCategoryKey(Inventory? item)
        {
            if (item == null)
            {
                return "retail";
            }

            return ResolvePrimaryInventoryCategoryKey(item.CategoryNavigation?.CategoryName ?? item.Category);
        }

        public static string ResolvePrimaryInventoryCategoryKey(string? rawCategoryName)
        {
            var categoryName = (rawCategoryName ?? string.Empty).Trim();

            if (categoryName.Equals("Printing", StringComparison.OrdinalIgnoreCase))
            {
                return "printing";
            }

            if (categoryName.Equals("Photocopy", StringComparison.OrdinalIgnoreCase))
            {
                return "photocopy";
            }

            if (categoryName.Equals("Lamination", StringComparison.OrdinalIgnoreCase) ||
                categoryName.Contains("Lamination", StringComparison.OrdinalIgnoreCase))
            {
                return "lamination";
            }

            if (categoryName.Equals("Wholesale Printing Service", StringComparison.OrdinalIgnoreCase) ||
                categoryName.Equals("Wholesale", StringComparison.OrdinalIgnoreCase) ||
                categoryName.Contains("Wholesale", StringComparison.OrdinalIgnoreCase))
            {
                return "wholesale";
            }

            // Retail Products and any legacy non-service categories belong strictly to "retail"
            return "retail";
        }

        public static string ResolvePrimaryInventoryCategoryLabel(Inventory? item)
        {
            return ResolvePrimaryInventoryCategoryKey(item) switch
            {
                "printing" => "Printing",
                "photocopy" => "Photocopy",
                "lamination" => "Lamination",
                "wholesale" => "Wholesale Printing Service",
                _ => "Retail Products"
            };
        }

        public static bool TryParseReportCategoryKey(string? categoryFilter, out string key)
        {
            var trimmed = (categoryFilter ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                key = string.Empty;
                return false;
            }

            if (trimmed.Equals("Retail Products", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("retail", StringComparison.OrdinalIgnoreCase))
            {
                key = "retail";
                return true;
            }

            if (trimmed.Equals("Printing", StringComparison.OrdinalIgnoreCase))
            {
                key = "printing";
                return true;
            }

            if (trimmed.Equals("Photocopy", StringComparison.OrdinalIgnoreCase))
            {
                key = "photocopy";
                return true;
            }

            if (trimmed.Equals("Lamination", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Lamination", StringComparison.OrdinalIgnoreCase))
            {
                key = "lamination";
                return true;
            }

            if (trimmed.Equals("Wholesale Printing Service", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("wholesale", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Wholesale", StringComparison.OrdinalIgnoreCase))
            {
                key = "wholesale";
                return true;
            }

            key = ResolvePrimaryInventoryCategoryKey(trimmed);
            return true;
        }

        public static string FormatVariantSummary(Inventory? item)
        {
            if (item == null)
            {
                return string.Empty;
            }

            var baseSummary = FormatVariantSummary(item.Size, item.Layer, item.Color);
            if (!string.IsNullOrWhiteSpace(item.PaperType))
            {
                var paperType = item.PaperType.Trim();
                return string.IsNullOrWhiteSpace(baseSummary)
                    ? paperType
                    : $"{paperType} / {baseSummary}";
            }

            return baseSummary;
        }

        public static string FormatVariantSummary(string? size, string? layer, string? color)
        {
            var parts = new List<string>(3);
            if (!string.IsNullOrWhiteSpace(size))
            {
                parts.Add(size.Trim());
            }

            if (!string.IsNullOrWhiteSpace(layer))
            {
                parts.Add(layer.Trim());
            }

            if (!string.IsNullOrWhiteSpace(color))
            {
                var trimmedColor = color.Trim();
                // Avoid duplicating color if legacy layer already contains it (e.g. "Top White")
                if (string.IsNullOrWhiteSpace(layer) ||
                    !layer.Contains(trimmedColor, StringComparison.OrdinalIgnoreCase))
                {
                    parts.Add(trimmedColor);
                }
            }

            return string.Join(" / ", parts);
        }

        public static string BuildSuggestedItemName(string categoryName, string? size, string? layer, string? color)
        {
            var parts = new List<string>(4);
            var canonicalCategory = NormalizeCategoryName(categoryName);
            if (!string.IsNullOrWhiteSpace(canonicalCategory))
            {
                parts.Add(canonicalCategory);
            }

            if (!string.IsNullOrWhiteSpace(size))
            {
                parts.Add(size.Trim());
            }

            if (!string.IsNullOrWhiteSpace(layer))
            {
                parts.Add(layer.Trim());
            }

            if (!string.IsNullOrWhiteSpace(color))
            {
                parts.Add(color.Trim());
            }

            return string.Join(" - ", parts);
        }

        public static string FormatDisplayName(Inventory? item)
        {
            if (item == null)
            {
                return string.Empty;
            }

            var baseName = item.ItemName?.Trim() ?? string.Empty;
            var summary = FormatVariantSummary(item);

            if (string.IsNullOrWhiteSpace(summary))
            {
                return baseName;
            }

            // If ItemName already includes every variant attribute, avoid redundant suffix
            var variantTokens = summary.Split(" / ", StringSplitOptions.RemoveEmptyEntries);
            if (variantTokens.All(token => baseName.Contains(token, StringComparison.OrdinalIgnoreCase)))
            {
                return baseName;
            }

            return $"{baseName} ({summary})";
        }
    }
}
