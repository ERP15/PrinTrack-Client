using System.Text.RegularExpressions;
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

        public static readonly string[] CarbonlessBookletSizes =
        {
            "1/4 Long",
            "1/3 Long",
            "1/2 Short",
            "1/2 Long",
            "1 Whole Short"
        };

        public static readonly string[] CarbonlessBookletPlies =
        {
            "50X2",
            "50X3",
            "50X4",
            "50X5"
        };

        public static readonly IReadOnlyDictionary<string, decimal> DefaultBondPaperBookletPrices =
            new Dictionary<string, decimal>(StringComparer.Ordinal)
            {
                // 1/4 Long
                ["Bond Paper 1/4 Long 50X2"] = 50.00m,
                ["Bond Paper 1/4 Long 50X3"] = 55.00m,
                ["Bond Paper 1/4 Long 50X4"] = 70.00m,
                ["Bond Paper 1/4 Long 50X5"] = 80.00m,

                // 1/3 Long
                ["Bond Paper 1/3 Long 50X2"] = 55.00m,
                ["Bond Paper 1/3 Long 50X3"] = 60.00m,
                ["Bond Paper 1/3 Long 50X4"] = 70.00m,
                ["Bond Paper 1/3 Long 50X5"] = 90.00m,

                // 1/2 Short
                ["Bond Paper 1/2 Short 50X2"] = 80.00m,
                ["Bond Paper 1/2 Short 50X3"] = 85.00m,
                ["Bond Paper 1/2 Short 50X4"] = 90.00m,
                ["Bond Paper 1/2 Short 50X5"] = 125.00m,

                // 1/2 Long
                ["Bond Paper 1/2 Long 50X2"] = 85.00m,
                ["Bond Paper 1/2 Long 50X3"] = 95.00m,
                ["Bond Paper 1/2 Long 50X4"] = 110.00m,
                ["Bond Paper 1/2 Long 50X5"] = 125.00m,

                // 1 Whole Short
                ["Bond Paper 1 Whole Short 50X2"] = 150.00m,
                ["Bond Paper 1 Whole Short 50X3"] = 175.00m,
                ["Bond Paper 1 Whole Short 50X4"] = 200.00m,
                ["Bond Paper 1 Whole Short 50X5"] = 255.00m
            };

        public static readonly IReadOnlyDictionary<string, decimal> DefaultBondPaperBooklet100Prices =
            new Dictionary<string, decimal>(StringComparer.Ordinal)
            {
                // 1/4 Long (100 Bklts)
                ["Bond Paper 1/4 Long 50X2 (100+)"] = 45.00m,
                ["Bond Paper 1/4 Long 50X3 (100+)"] = 55.00m,
                ["Bond Paper 1/4 Long 50X4 (100+)"] = 60.00m,
                ["Bond Paper 1/4 Long 50X5 (100+)"] = 75.00m,

                // 1/3 Long (100 Bklts)
                ["Bond Paper 1/3 Long 50X2 (100+)"] = 55.00m,
                ["Bond Paper 1/3 Long 50X3 (100+)"] = 60.00m,
                ["Bond Paper 1/3 Long 50X4 (100+)"] = 75.00m,
                ["Bond Paper 1/3 Long 50X5 (100+)"] = 90.00m,

                // 1/2 Short (100 Bklts)
                ["Bond Paper 1/2 Short 50X2 (100+)"] = 70.00m,
                ["Bond Paper 1/2 Short 50X3 (100+)"] = 75.00m,
                ["Bond Paper 1/2 Short 50X4 (100+)"] = 85.00m,
                ["Bond Paper 1/2 Short 50X5 (100+)"] = 120.00m,

                // 1/2 Long (100 Bklts)
                ["Bond Paper 1/2 Long 50X2 (100+)"] = 75.00m,
                ["Bond Paper 1/2 Long 50X3 (100+)"] = 90.00m,
                ["Bond Paper 1/2 Long 50X4 (100+)"] = 105.00m,
                ["Bond Paper 1/2 Long 50X5 (100+)"] = 130.00m,

                // 1 Whole Short (100 Bklts)
                ["Bond Paper 1 Whole Short 50X2 (100+)"] = 145.00m,
                ["Bond Paper 1 Whole Short 50X3 (100+)"] = 170.00m,
                ["Bond Paper 1 Whole Short 50X4 (100+)"] = 193.00m,
                ["Bond Paper 1 Whole Short 50X5 (100+)"] = 250.00m
            };

        // Carbonless Paper prices are 2x of the Bond Paper quotation prices
        public static readonly IReadOnlyDictionary<string, decimal> DefaultCarbonlessBookletPrices =
            new Dictionary<string, decimal>(StringComparer.Ordinal)
            {
                // 1/4 Long
                ["Carbonless 1/4 Long 50X2"] = 100.00m,
                ["Carbonless 1/4 Long 50X3"] = 110.00m,
                ["Carbonless 1/4 Long 50X4"] = 140.00m,
                ["Carbonless 1/4 Long 50X5"] = 160.00m,

                // 1/3 Long
                ["Carbonless 1/3 Long 50X2"] = 110.00m,
                ["Carbonless 1/3 Long 50X3"] = 120.00m,
                ["Carbonless 1/3 Long 50X4"] = 140.00m,
                ["Carbonless 1/3 Long 50X5"] = 180.00m,

                // 1/2 Short
                ["Carbonless 1/2 Short 50X2"] = 160.00m,
                ["Carbonless 1/2 Short 50X3"] = 170.00m,
                ["Carbonless 1/2 Short 50X4"] = 180.00m,
                ["Carbonless 1/2 Short 50X5"] = 250.00m,

                // 1/2 Long
                ["Carbonless 1/2 Long 50X2"] = 170.00m,
                ["Carbonless 1/2 Long 50X3"] = 190.00m,
                ["Carbonless 1/2 Long 50X4"] = 220.00m,
                ["Carbonless 1/2 Long 50X5"] = 250.00m,

                // 1 Whole Short
                ["Carbonless 1 Whole Short 50X2"] = 300.00m,
                ["Carbonless 1 Whole Short 50X3"] = 350.00m,
                ["Carbonless 1 Whole Short 50X4"] = 400.00m,
                ["Carbonless 1 Whole Short 50X5"] = 510.00m
            };

        public static readonly IReadOnlyDictionary<string, decimal> DefaultCarbonlessBooklet100Prices =
            new Dictionary<string, decimal>(StringComparer.Ordinal)
            {
                // 1/4 Long (100 Bklts)
                ["Carbonless 1/4 Long 50X2 (100+)"] = 90.00m,
                ["Carbonless 1/4 Long 50X3 (100+)"] = 110.00m,
                ["Carbonless 1/4 Long 50X4 (100+)"] = 120.00m,
                ["Carbonless 1/4 Long 50X5 (100+)"] = 150.00m,

                // 1/3 Long (100 Bklts)
                ["Carbonless 1/3 Long 50X2 (100+)"] = 110.00m,
                ["Carbonless 1/3 Long 50X3 (100+)"] = 120.00m,
                ["Carbonless 1/3 Long 50X4 (100+)"] = 150.00m,
                ["Carbonless 1/3 Long 50X5 (100+)"] = 180.00m,

                // 1/2 Short (100 Bklts)
                ["Carbonless 1/2 Short 50X2 (100+)"] = 140.00m,
                ["Carbonless 1/2 Short 50X3 (100+)"] = 150.00m,
                ["Carbonless 1/2 Short 50X4 (100+)"] = 170.00m,
                ["Carbonless 1/2 Short 50X5 (100+)"] = 240.00m,

                // 1/2 Long (100 Bklts)
                ["Carbonless 1/2 Long 50X2 (100+)"] = 150.00m,
                ["Carbonless 1/2 Long 50X3 (100+)"] = 180.00m,
                ["Carbonless 1/2 Long 50X4 (100+)"] = 210.00m,
                ["Carbonless 1/2 Long 50X5 (100+)"] = 260.00m,

                // 1 Whole Short (100 Bklts)
                ["Carbonless 1 Whole Short 50X2 (100+)"] = 290.00m,
                ["Carbonless 1 Whole Short 50X3 (100+)"] = 340.00m,
                ["Carbonless 1 Whole Short 50X4 (100+)"] = 386.00m,
                ["Carbonless 1 Whole Short 50X5 (100+)"] = 500.00m
            };

        public static readonly IReadOnlyDictionary<string, decimal> DefaultWholesaleServicePrices =
            BuildDefaultWholesaleServicePrices();

        private static IReadOnlyDictionary<string, decimal> BuildDefaultWholesaleServicePrices()
        {
            var prices = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var size in CarbonlessBookletSizes)
            {
                foreach (var ply in CarbonlessBookletPlies)
                {
                    var bondStdKey = BuildBondPaperBookletOptionKey(size, ply, 10);
                    if (DefaultBondPaperBookletPrices.TryGetValue(bondStdKey, out var bondStdPrice))
                    {
                        prices[bondStdKey] = bondStdPrice;
                    }
                }
                foreach (var ply in CarbonlessBookletPlies)
                {
                    var bondBulkKey = BuildBondPaperBookletOptionKey(size, ply, 100);
                    if (DefaultBondPaperBooklet100Prices.TryGetValue(bondBulkKey, out var bondBulkPrice))
                    {
                        prices[bondBulkKey] = bondBulkPrice;
                    }
                }
            }
            foreach (var size in CarbonlessBookletSizes)
            {
                foreach (var ply in CarbonlessBookletPlies)
                {
                    var stdKey = BuildCarbonlessBookletOptionKey(size, ply, 10);
                    if (DefaultCarbonlessBookletPrices.TryGetValue(stdKey, out var stdPrice))
                    {
                        prices[stdKey] = stdPrice;
                    }
                }
                foreach (var ply in CarbonlessBookletPlies)
                {
                    var bulkKey = BuildCarbonlessBookletOptionKey(size, ply, 100);
                    if (DefaultCarbonlessBooklet100Prices.TryGetValue(bulkKey, out var bulkPrice))
                    {
                        prices[bulkKey] = bulkPrice;
                    }
                }
            }
            prices["Newsprint - Short"] = 350.00m;
            prices["Newsprint - Long"] = 420.00m;
            return prices;
        }

        public static string BuildBondPaperBookletOptionKey(string size, string ply, int quantity = 1)
        {
            var matchedSize = CarbonlessBookletSizes.FirstOrDefault(s => s.Equals(size?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? size?.Trim() ?? string.Empty;
            var matchedPly = CarbonlessBookletPlies.FirstOrDefault(p => p.Equals(ply?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? ply?.Trim().ToUpperInvariant() ?? string.Empty;
            return quantity >= 100
                ? $"Bond Paper {matchedSize} {matchedPly} (100+)"
                : $"Bond Paper {matchedSize} {matchedPly}";
        }

        public static string BuildCarbonlessBookletOptionKey(string size, string ply, int quantity = 1)
        {
            var matchedSize = CarbonlessBookletSizes.FirstOrDefault(s => s.Equals(size?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? size?.Trim() ?? string.Empty;
            var matchedPly = CarbonlessBookletPlies.FirstOrDefault(p => p.Equals(ply?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? ply?.Trim().ToUpperInvariant() ?? string.Empty;
            return quantity >= 100
                ? $"Carbonless {matchedSize} {matchedPly} (100+)"
                : $"Carbonless {matchedSize} {matchedPly}";
        }

        public static string BuildWholesaleBookletOptionKey(string wholesaleType, string size, string ply, int quantity = 1)
        {
            return string.Equals(wholesaleType?.Trim(), "Bond Paper", StringComparison.OrdinalIgnoreCase)
                ? BuildBondPaperBookletOptionKey(size, ply, quantity)
                : BuildCarbonlessBookletOptionKey(size, ply, quantity);
        }

        /// <summary>
        /// Calculates per-color sheet consumption for a wholesale booklet order:
        /// 1 booklet = 50 sets; sheets per color = ceil((bookletQty * 50) / outsPerFullSheet); 1 ream = 500 sheets.
        /// </summary>
        public static (string BasePaperSize, int OutsPerSheet, int SheetsPerColor, decimal ReamsPerColor) CalculateWholesaleBookletPaperConsumption(
            string? bookletSize,
            int bookletQty)
        {
            var normalized = (bookletSize ?? string.Empty).Trim();
            var (basePaperSize, outsPerSheet) = normalized.ToLowerInvariant() switch
            {
                "1/4 long" => ("Long", 4),
                "1/3 long" => ("Long", 3),
                "1/2 short" => ("Short", 2),
                "1/2 long" => ("Long", 2),
                "1 whole short" => ("Short", 1),
                _ => (normalized.Contains("Short", StringComparison.OrdinalIgnoreCase) ? "Short" : "Long", 1)
            };

            if (bookletQty <= 0)
            {
                return (basePaperSize, outsPerSheet, 0, 0m);
            }

            var totalSets = bookletQty * 50m;
            var sheetsPerColor = (int)Math.Ceiling(totalSets / outsPerSheet);
            var reamsPerColor = Math.Round(sheetsPerColor / 500m, 4, MidpointRounding.AwayFromZero);
            return (basePaperSize, outsPerSheet, sheetsPerColor, reamsPerColor);
        }

        public static bool TryGetCarbonlessBookletDefaultPrice(string? size, string? ply, out decimal price)
        {
            price = 0m;
            if (string.IsNullOrWhiteSpace(size) || string.IsNullOrWhiteSpace(ply))
            {
                return false;
            }

            var key = BuildCarbonlessBookletOptionKey(size, ply);
            return DefaultCarbonlessBookletPrices.TryGetValue(key, out price);
        }

        public static bool IsCarbonlessBookletVariant(string? size, string? ply)
        {
            return !string.IsNullOrWhiteSpace(size) &&
                   !string.IsNullOrWhiteSpace(ply) &&
                   CarbonlessBookletSizes.Any(s => s.Equals(size.Trim(), StringComparison.OrdinalIgnoreCase)) &&
                   CarbonlessBookletPlies.Any(p => p.Equals(ply.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public static bool ValidateAndNormalizeWholesaleCarbonlessBooklet(
            string? rawSize,
            string? rawPly,
            out NormalizedPaperVariant normalized,
            out List<(string Field, string Message)> errors)
        {
            errors = new List<(string Field, string Message)>();
            var sizeInput = rawSize?.Trim();
            var plyInput = rawPly?.Trim();

            var matchedSize = CarbonlessBookletSizes.FirstOrDefault(s => s.Equals(sizeInput, StringComparison.OrdinalIgnoreCase));
            if (matchedSize == null)
            {
                errors.Add(("Size", $"Please select a valid Carbonless booklet size ({string.Join(", ", CarbonlessBookletSizes)})."));
            }

            var matchedPly = CarbonlessBookletPlies.FirstOrDefault(p => p.Equals(plyInput, StringComparison.OrdinalIgnoreCase));
            if (matchedPly == null)
            {
                errors.Add(("Layer", $"Please select a valid Carbonless ply/sets option ({string.Join(", ", CarbonlessBookletPlies)})."));
            }

            var variantSummary = FormatVariantSummary(matchedSize, matchedPly, null);
            var variantKey = errors.Count == 0
                ? BuildVariantKey(CarbonlessPaper, matchedSize, matchedPly, null)
                : null;

            normalized = new NormalizedPaperVariant
            {
                CategoryName = CarbonlessPaper,
                Size = matchedSize,
                Layer = matchedPly,
                Color = null,
                VariantKey = variantKey,
                VariantSummary = variantSummary,
                SuggestedItemName = BuildSuggestedItemName(CarbonlessPaper, matchedSize, matchedPly, null)
            };

            return errors.Count == 0;
        }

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

        public static object GetWholesaleCarbonlessBookletCatalogPayload()
        {
            var standardPrices = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

            foreach (var size in CarbonlessBookletSizes)
            {
                foreach (var ply in CarbonlessBookletPlies)
                {
                    var key = $"{size}|{ply}";
                    if (TryGetCarbonlessBookletDefaultPrice(size, ply, out var stdPrice))
                    {
                        standardPrices[key] = stdPrice;
                    }
                }
            }

            return new
            {
                categoryName = CarbonlessPaper,
                sizes = CarbonlessBookletSizes,
                plies = CarbonlessBookletPlies,
                unit = "Booklet",
                standardPrices
            };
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

        private static readonly string[] WholesaleExtractSizes =
        {
            "1 Whole Short",
            "1/4 Long",
            "1/3 Long",
            "1/2 Short",
            "1/2 Long",
            "Short",
            "Long",
            "Legal",
            "A4",
            "A3"
        };

        private static readonly string[] WholesaleExtractColors =
        {
            "White",
            "Yellow",
            "Blue",
            "Green",
            "Pink"
        };

        public static (string CleanItemName, string? Size, string? Color, bool Changed) ExtractWholesaleColorAndSizeFromItemName(
            string? rawItemName,
            string? existingSize,
            string? existingColor)
        {
            var originalName = (rawItemName ?? string.Empty).Trim();
            var workingName = originalName;
            var size = string.IsNullOrWhiteSpace(existingSize) ? null : existingSize.Trim();
            var color = string.IsNullOrWhiteSpace(existingColor) ? null : existingColor.Trim();

            if (!string.IsNullOrWhiteSpace(workingName))
            {
                foreach (var candidateSize in WholesaleExtractSizes)
                {
                    var pattern = $@"(?<![A-Za-z0-9]){Regex.Escape(candidateSize)}(?![A-Za-z0-9])";
                    if (Regex.IsMatch(workingName, pattern, RegexOptions.IgnoreCase))
                    {
                        if (string.IsNullOrWhiteSpace(size))
                        {
                            size = candidateSize;
                        }
                        workingName = Regex.Replace(workingName, pattern, " ", RegexOptions.IgnoreCase);
                        break;
                    }
                }

                foreach (var candidateColor in WholesaleExtractColors)
                {
                    var pattern = $@"(?<![A-Za-z0-9]){Regex.Escape(candidateColor)}(?![A-Za-z0-9])";
                    if (Regex.IsMatch(workingName, pattern, RegexOptions.IgnoreCase))
                    {
                        if (string.IsNullOrWhiteSpace(color))
                        {
                            color = candidateColor;
                        }
                        workingName = Regex.Replace(workingName, pattern, " ", RegexOptions.IgnoreCase);
                        break;
                    }
                }

                workingName = Regex.Replace(workingName, @"\s+", " ").Trim();
                workingName = Regex.Replace(workingName, @"^[\-\/,:()]+|[\-\/,:()]+$", string.Empty).Trim();
                workingName = Regex.Replace(workingName, @"\s*[\-\/]\s*$", string.Empty).Trim();
            }

            var cleanName = string.IsNullOrWhiteSpace(workingName) ? originalName : workingName;
            var changed =
                !string.Equals(cleanName, originalName, StringComparison.Ordinal) ||
                !string.Equals(size ?? string.Empty, existingSize?.Trim() ?? string.Empty, StringComparison.Ordinal) ||
                !string.Equals(color ?? string.Empty, existingColor?.Trim() ?? string.Empty, StringComparison.Ordinal);

            return (cleanName, size, color, changed);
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
