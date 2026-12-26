using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrintTrack.Migrations
{
    /// <inheritdoc />
    public partial class UpdatePaperCategoriesAndVariants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Standardize Copy Paper category name to "Copy Paper – 70 GSM" while preserving CategoryID
            migrationBuilder.Sql(@"
UPDATE `Categories`
SET `CategoryName` = 'Copy Paper – 70 GSM'
WHERE `CategoryName` IN ('Copy Paper', 'Copy Paper - 70 GSM')
  AND NOT EXISTS (
      SELECT 1
      FROM (SELECT `CategoryID` FROM `Categories` WHERE `CategoryName` = 'Copy Paper – 70 GSM') AS existing_copy
  );");

            migrationBuilder.Sql(@"
UPDATE `Inventory` i
INNER JOIN `Categories` c ON i.`CategoryID` = c.`CategoryID`
SET i.`Category` = 'Copy Paper – 70 GSM'
WHERE c.`CategoryName` = 'Copy Paper – 70 GSM'
  AND (i.`Category` IS NULL OR i.`Category` IN ('Copy Paper', 'Copy Paper - 70 GSM'));");

            // 2. Ensure all 4 required paper categories exist
            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Bond Paper'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Bond Paper');");

            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Carbonless Paper'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Carbonless Paper');");

            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Copy Paper – 70 GSM'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Copy Paper – 70 GSM');");

            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Newsprint'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Newsprint');");

            // 3. Normalize any legacy Carbonless Paper rows that stored combined Layer values (e.g., 'Top White')
            migrationBuilder.Sql(@"
UPDATE `Inventory` i
INNER JOIN `Categories` c ON i.`CategoryID` = c.`CategoryID`
SET i.`Color` = CASE
        WHEN (i.`Color` IS NULL OR TRIM(i.`Color`) = '') AND LOCATE(' ', TRIM(i.`Layer`)) > 0
            THEN TRIM(SUBSTRING(TRIM(i.`Layer`), LOCATE(' ', TRIM(i.`Layer`)) + 1))
        ELSE i.`Color`
    END,
    i.`Layer` = CASE
        WHEN LOCATE(' ', TRIM(i.`Layer`)) > 0
            THEN TRIM(SUBSTRING_INDEX(TRIM(i.`Layer`), ' ', 1))
        ELSE i.`Layer`
    END
WHERE c.`CategoryName` = 'Carbonless Paper'
  AND i.`Layer` IS NOT NULL
  AND LOCATE(' ', TRIM(i.`Layer`)) > 0;");

            // 4. Add nullable VariantKey for database-level duplicate-variant protection
            //    (NULL is allowed for legacy non-variant rows so existing records are preserved)
            migrationBuilder.AddColumn<string>(
                name: "VariantKey",
                table: "Inventory",
                type: "varchar(150)",
                maxLength: 150,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            // 5. Backfill VariantKey for existing valid paper variant rows (first row per unique variant)
            migrationBuilder.Sql(@"
UPDATE `Inventory` target
INNER JOIN (
    SELECT
        sub.`ItemID`,
        sub.`CandidateKey`,
        ROW_NUMBER() OVER (PARTITION BY sub.`CandidateKey` ORDER BY sub.`ItemID`) AS rn
    FROM (
        SELECT
            i.`ItemID`,
            CASE
                WHEN c.`CategoryName` = 'Bond Paper'
                     AND LOWER(TRIM(COALESCE(i.`Size`, ''))) IN ('short', 'long')
                     AND LOWER(TRIM(COALESCE(i.`Color`, ''))) IN ('white', 'yellow', 'blue', 'green', 'pink')
                    THEN CONCAT('bond paper|', LOWER(TRIM(i.`Size`)), '||', LOWER(TRIM(i.`Color`)))
                WHEN c.`CategoryName` = 'Carbonless Paper'
                     AND LOWER(TRIM(COALESCE(i.`Size`, ''))) IN ('short', 'long')
                     AND (
                         (LOWER(TRIM(COALESCE(i.`Layer`, ''))) = 'top' AND LOWER(TRIM(COALESCE(i.`Color`, ''))) = 'white')
                         OR (LOWER(TRIM(COALESCE(i.`Layer`, ''))) IN ('middle', 'bottom') AND LOWER(TRIM(COALESCE(i.`Color`, ''))) IN ('yellow', 'blue', 'green', 'pink'))
                     )
                    THEN CONCAT('carbonless paper|', LOWER(TRIM(i.`Size`)), '|', LOWER(TRIM(i.`Layer`)), '|', LOWER(TRIM(i.`Color`)))
                WHEN c.`CategoryName` = 'Copy Paper – 70 GSM'
                     AND LOWER(TRIM(COALESCE(i.`Size`, ''))) IN ('short', 'a4', 'long')
                    THEN CONCAT('copy paper – 70 gsm|', LOWER(TRIM(i.`Size`)), '||')
                WHEN c.`CategoryName` = 'Newsprint'
                     AND LOWER(TRIM(COALESCE(i.`Size`, ''))) IN ('short', 'long')
                    THEN CONCAT('newsprint|', LOWER(TRIM(i.`Size`)), '||')
                ELSE NULL
            END AS `CandidateKey`
        FROM `Inventory` i
        INNER JOIN `Categories` c ON i.`CategoryID` = c.`CategoryID`
    ) sub
    WHERE sub.`CandidateKey` IS NOT NULL
) resolved ON target.`ItemID` = resolved.`ItemID` AND resolved.rn = 1
SET target.`VariantKey` = resolved.`CandidateKey`
WHERE target.`VariantKey` IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_VariantKey",
                table: "Inventory",
                column: "VariantKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Inventory_VariantKey",
                table: "Inventory");

            migrationBuilder.DropColumn(
                name: "VariantKey",
                table: "Inventory");
        }
    }
}
