using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PrintTrack.Data;

#nullable disable

namespace PrintTrack.Migrations
{
    [DbContext(typeof(ApplicationDBContext))]
    [Migration("20261204145000_AddInventoryPaperTypeAndServiceCategories")]
    public partial class AddInventoryPaperTypeAndServiceCategories : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
SET @col_exists = (
    SELECT COUNT(*)
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE()
      AND TABLE_NAME = 'Inventory'
      AND COLUMN_NAME = 'PaperType'
);
SET @sql = IF(@col_exists = 0,
    'ALTER TABLE `Inventory` ADD COLUMN `PaperType` varchar(100) CHARACTER SET utf8mb4 NULL;',
    'SELECT 1;'
);
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;");

            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Retail Products'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Retail Products');");

            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Printing'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Printing');");

            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Photocopy'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Photocopy');");

            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Lamination'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Lamination');");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
SET @col_exists = (
    SELECT COUNT(*)
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE()
      AND TABLE_NAME = 'Inventory'
      AND COLUMN_NAME = 'PaperType'
);
SET @sql = IF(@col_exists > 0,
    'ALTER TABLE `Inventory` DROP COLUMN `PaperType`;',
    'SELECT 1;'
);
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;");
        }
    }
}
