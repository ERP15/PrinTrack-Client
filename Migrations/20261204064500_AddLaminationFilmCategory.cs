using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PrintTrack.Data;

#nullable disable

namespace PrintTrack.Migrations
{
    [DbContext(typeof(ApplicationDBContext))]
    [Migration("20261204064500_AddLaminationFilmCategory")]
    public partial class AddLaminationFilmCategory : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
INSERT INTO `Categories` (`CategoryName`)
SELECT 'Lamination Film'
WHERE NOT EXISTS (SELECT 1 FROM `Categories` WHERE `CategoryName` = 'Lamination Film');");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only remove the category if no inventory items reference it
            migrationBuilder.Sql(@"
DELETE c FROM `Categories` c
WHERE c.`CategoryName` = 'Lamination Film'
  AND NOT EXISTS (SELECT 1 FROM `Inventory` i WHERE i.`CategoryID` = c.`CategoryID`);");
        }
    }
}
