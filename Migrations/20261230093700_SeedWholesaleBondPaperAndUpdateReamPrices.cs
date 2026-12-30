using System.Globalization;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PrintTrack.Data;

#nullable disable

namespace PrintTrack.Migrations
{
    [DbContext(typeof(ApplicationDBContext))]
    [Migration("20261230093700_SeedWholesaleBondPaperAndUpdateReamPrices")]
    public partial class SeedWholesaleBondPaperAndUpdateReamPrices : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Ensure Wholesale Printing Service category exists
            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Wholesale Printing Service'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Wholesale Printing Service');");

            // Seed all 18 Wholesale Bond Paper variants (Short & Long x Top White, Middle/Bottom Yellow, Blue, Green, Pink)
            var bondVariants = new (string ItemName, string Size, string Color, decimal UnitPrice)[]
            {
                // Long
                ("BOND PAPER TOP",    "Long",  "White",  190.00m),
                ("BOND PAPER MIDDLE", "Long",  "Yellow", 220.00m),
                ("BOND PAPER MIDDLE", "Long",  "Blue",   220.00m),
                ("BOND PAPER MIDDLE", "Long",  "Green",  220.00m),
                ("BOND PAPER MIDDLE", "Long",  "Pink",   220.00m),
                ("BOND PAPER BOTTOM", "Long",  "Yellow", 220.00m),
                ("BOND PAPER BOTTOM", "Long",  "Blue",   220.00m),
                ("BOND PAPER BOTTOM", "Long",  "Green",  220.00m),
                ("BOND PAPER BOTTOM", "Long",  "Pink",   220.00m),

                // Short
                ("BOND PAPER TOP",    "Short", "White",  180.00m),
                ("BOND PAPER MIDDLE", "Short", "Yellow", 200.00m),
                ("BOND PAPER MIDDLE", "Short", "Blue",   200.00m),
                ("BOND PAPER MIDDLE", "Short", "Green",  200.00m),
                ("BOND PAPER MIDDLE", "Short", "Pink",   200.00m),
                ("BOND PAPER BOTTOM", "Short", "Yellow", 200.00m),
                ("BOND PAPER BOTTOM", "Short", "Blue",   200.00m),
                ("BOND PAPER BOTTOM", "Short", "Green",  200.00m),
                ("BOND PAPER BOTTOM", "Short", "Pink",   200.00m)
            };

            foreach (var (itemName, size, color, unitPrice) in bondVariants)
            {
                var priceSql = unitPrice.ToString("0.00", CultureInfo.InvariantCulture);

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
    NULL,
    '{size}',
    NULL,
    '{color}',
    NULL,
    'Wholesale Printing Service',
    500,
    'Booklet',
    {priceSql},
    100,
    0,
    'Active',
    NOW()
FROM `Categories` c
WHERE c.`CategoryName` = 'Wholesale Printing Service'
  AND NOT EXISTS (
      SELECT 1 FROM `Inventory` i
      WHERE i.`Category` = 'Wholesale Printing Service'
        AND UPPER(i.`ItemName`) = '{itemName}'
        AND UPPER(COALESCE(i.`Size`, '')) = '{size.ToUpperInvariant()}'
        AND UPPER(COALESCE(i.`Color`, '')) = '{color.ToUpperInvariant()}'
  )
LIMIT 1;");
            }

            // Update UnitPrice (price per ream) for all Wholesale Printing Service items
            // 1. Newsprint (Short: 100.00, Long: 150.00)
            migrationBuilder.Sql(@"
UPDATE `Inventory`
SET `UnitPrice` = 100.00
WHERE `Category` = 'Wholesale Printing Service'
  AND UPPER(`ItemName`) LIKE '%NEWSPRINT%'
  AND (UPPER(COALESCE(`Size`, '')) = 'SHORT' OR UPPER(`ItemName`) LIKE '%SHORT%');");

            migrationBuilder.Sql(@"
UPDATE `Inventory`
SET `UnitPrice` = 150.00
WHERE `Category` = 'Wholesale Printing Service'
  AND UPPER(`ItemName`) LIKE '%NEWSPRINT%'
  AND (UPPER(COALESCE(`Size`, '')) = 'LONG' OR UPPER(`ItemName`) LIKE '%LONG%');");

            // 2. Bond Paper (Short White: 180.00, Short Colored: 200.00, Long White: 190.00, Long Colored: 220.00)
            migrationBuilder.Sql(@"
UPDATE `Inventory`
SET `UnitPrice` = CASE
    WHEN UPPER(COALESCE(`Color`, '')) = 'WHITE' OR UPPER(`ItemName`) LIKE '%WHITE%' THEN 180.00
    ELSE 200.00
END
WHERE `Category` = 'Wholesale Printing Service'
  AND (UPPER(`ItemName`) LIKE '%BOND%' OR UPPER(COALESCE(`PaperType`, '')) = 'BOND PAPER')
  AND (UPPER(COALESCE(`Size`, '')) = 'SHORT' OR UPPER(`ItemName`) LIKE '%SHORT%');");

            migrationBuilder.Sql(@"
UPDATE `Inventory`
SET `UnitPrice` = CASE
    WHEN UPPER(COALESCE(`Color`, '')) = 'WHITE' OR UPPER(`ItemName`) LIKE '%WHITE%' THEN 190.00
    ELSE 220.00
END
WHERE `Category` = 'Wholesale Printing Service'
  AND (UPPER(`ItemName`) LIKE '%BOND%' OR UPPER(COALESCE(`PaperType`, '')) = 'BOND PAPER')
  AND (UPPER(COALESCE(`Size`, '')) = 'LONG' OR UPPER(`ItemName`) LIKE '%LONG%');");

            // 3. Carbonless Paper (Short: 310.00, Long: 365.00)
            migrationBuilder.Sql(@"
UPDATE `Inventory`
SET `UnitPrice` = 310.00
WHERE `Category` = 'Wholesale Printing Service'
  AND UPPER(`ItemName`) NOT LIKE '%NEWSPRINT%'
  AND UPPER(`ItemName`) NOT LIKE '%BOND%'
  AND UPPER(COALESCE(`PaperType`, '')) <> 'BOND PAPER'
  AND (UPPER(COALESCE(`Size`, '')) = 'SHORT' OR UPPER(`ItemName`) LIKE '%SHORT%');");

            migrationBuilder.Sql(@"
UPDATE `Inventory`
SET `UnitPrice` = 365.00
WHERE `Category` = 'Wholesale Printing Service'
  AND UPPER(`ItemName`) NOT LIKE '%NEWSPRINT%'
  AND UPPER(`ItemName`) NOT LIKE '%BOND%'
  AND UPPER(COALESCE(`PaperType`, '')) <> 'BOND PAPER'
  AND (UPPER(COALESCE(`Size`, '')) = 'LONG' OR UPPER(`ItemName`) LIKE '%LONG%');");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DELETE FROM `Inventory`
WHERE `Category` = 'Wholesale Printing Service'
  AND UPPER(`ItemName`) IN ('BOND PAPER TOP', 'BOND PAPER MIDDLE', 'BOND PAPER BOTTOM');");
        }
    }
}
