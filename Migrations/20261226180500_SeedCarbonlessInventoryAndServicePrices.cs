using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PrintTrack.Data;

#nullable disable

namespace PrintTrack.Migrations
{
    [DbContext(typeof(ApplicationDBContext))]
    [Migration("20261226180500_SeedCarbonlessInventoryAndServicePrices")]
    public partial class SeedCarbonlessInventoryAndServicePrices : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Ensure required categories exist
            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Carbonless Paper'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Carbonless Paper');");

            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Wholesale Printing Service'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Wholesale Printing Service');");

            // Seed all 18 Carbonless Paper variants (Short & Long x Top White, Middle/Bottom Yellow, Blue, Green, Pink)
            var variants = new (string Size, string Layer, string Color, decimal UnitPrice)[]
            {
                ("Short", "Top",    "White",  310.00m),
                ("Short", "Middle", "Yellow", 310.00m),
                ("Short", "Middle", "Blue",   310.00m),
                ("Short", "Middle", "Green",  310.00m),
                ("Short", "Middle", "Pink",   310.00m),
                ("Short", "Bottom", "Yellow", 310.00m),
                ("Short", "Bottom", "Blue",   310.00m),
                ("Short", "Bottom", "Green",  310.00m),
                ("Short", "Bottom", "Pink",   310.00m),
                ("Long",  "Top",    "White",  365.00m),
                ("Long",  "Middle", "Yellow", 365.00m),
                ("Long",  "Middle", "Blue",   365.00m),
                ("Long",  "Middle", "Green",  365.00m),
                ("Long",  "Middle", "Pink",   365.00m),
                ("Long",  "Bottom", "Yellow", 365.00m),
                ("Long",  "Bottom", "Blue",   365.00m),
                ("Long",  "Bottom", "Green",  365.00m),
                ("Long",  "Bottom", "Pink",   365.00m)
            };

            foreach (var (size, layer, color, unitPrice) in variants)
            {
                var itemName = $"Carbonless Paper - {size} - {layer} - {color}";
                var variantKey = $"wholesale|carbonless paper|{size.ToLowerInvariant()}|{layer.ToLowerInvariant()}|{color.ToLowerInvariant()}";
                var priceSql = unitPrice.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

                migrationBuilder.Sql($@"
INSERT INTO `Inventory` (
    `ItemName`,
    `CategoryID`,
    `PaperType`,
    `Size`,
    `Layer`,
    `Color`,
    `VariantKey`,
    `Category`,
    `Quantity`,
    `Unit`,
    `UnitPrice`,
    `ReorderLevel`,
    `IsReorderLevelManuallySet`,
    `Status`,
    `DateAdded`
)
SELECT
    '{itemName}',
    c.`CategoryID`,
    'Carbonless Paper',
    '{size}',
    '{layer}',
    '{color}',
    '{variantKey}',
    'Wholesale Printing Service',
    10,
    'Pack',
    {priceSql},
    2,
    0,
    'Active',
    NOW()
FROM `Categories` c
WHERE c.`CategoryName` = 'Wholesale Printing Service'
  AND NOT EXISTS (
      SELECT 1 FROM `Inventory` i
      WHERE i.`VariantKey` = '{variantKey}'
  )
LIMIT 1;");
            }

            // Ensure Wholesale Printing Service Carbonless default service prices exist
            var servicePrices = new (string OptionKey, decimal UnitPrice)[]
            {
                ("Carbonless Short - Top White",      310.00m),
                ("Carbonless Short - Middle Colored", 310.00m),
                ("Carbonless Short - Bottom Colored", 310.00m),
                ("Carbonless Long - Top White",       365.00m),
                ("Carbonless Long - Middle Colored",  365.00m),
                ("Carbonless Long - Bottom Colored",  365.00m)
            };

            foreach (var (optionKey, unitPrice) in servicePrices)
            {
                var priceSql = unitPrice.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

                migrationBuilder.Sql($@"
INSERT INTO `ServicePrices` (`ServiceType`, `OptionKey`, `UnitPrice`, `IsActive`)
SELECT 'Wholesale Printing Service', '{optionKey}', {priceSql}, 1
WHERE NOT EXISTS (
    SELECT 1 FROM `ServicePrices`
    WHERE `ServiceType` = 'Wholesale Printing Service'
      AND `OptionKey` = '{optionKey}'
);");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DELETE FROM `Inventory`
WHERE `VariantKey` LIKE 'wholesale|carbonless paper|%'
  AND `ItemID` NOT IN (SELECT DISTINCT `ItemID` FROM `SalesDetails` WHERE `ItemID` IS NOT NULL);");
        }
    }
}
