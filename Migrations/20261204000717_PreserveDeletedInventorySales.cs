using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PrintTrack.Data;

#nullable disable

namespace PrintTrack.Migrations
{
    [DbContext(typeof(ApplicationDBContext))]
    [Migration("20261204000717_PreserveDeletedInventorySales")]
    public partial class PreserveDeletedInventorySales : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ItemName",
                table: "SalesDetails",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.Sql(
                "UPDATE `SalesDetails` sd " +
                "INNER JOIN `Inventory` i ON i.`ItemID` = sd.`ItemID` " +
                "SET sd.`ItemName` = i.`ItemName` " +
                "WHERE sd.`ItemID` IS NOT NULL;");

            migrationBuilder.DropForeignKey(
                name: "FK_SalesDetails_Inventory_ItemID",
                table: "SalesDetails");

            migrationBuilder.AddForeignKey(
                name: "FK_SalesDetails_Inventory_ItemID",
                table: "SalesDetails",
                column: "ItemID",
                principalTable: "Inventory",
                principalColumn: "ItemID",
                onDelete: ReferentialAction.SetNull);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SalesDetails_Inventory_ItemID",
                table: "SalesDetails");

            migrationBuilder.AddForeignKey(
                name: "FK_SalesDetails_Inventory_ItemID",
                table: "SalesDetails",
                column: "ItemID",
                principalTable: "Inventory",
                principalColumn: "ItemID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.DropColumn(
                name: "ItemName",
                table: "SalesDetails");
        }
    }
}
