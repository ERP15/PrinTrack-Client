using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrintTrack.Migrations
{
    /// <inheritdoc />
    public partial class UpdateInventoryCascadeDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GSM",
                table: "Inventory");

            migrationBuilder.CreateIndex(
                name: "IX_SalesDetails_ItemID",
                table: "SalesDetails",
                column: "ItemID");

            migrationBuilder.AddForeignKey(
                name: "FK_SalesDetails_Inventory_ItemID",
                table: "SalesDetails",
                column: "ItemID",
                principalTable: "Inventory",
                principalColumn: "ItemID",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SalesDetails_Inventory_ItemID",
                table: "SalesDetails");

            migrationBuilder.DropIndex(
                name: "IX_SalesDetails_ItemID",
                table: "SalesDetails");

            migrationBuilder.AddColumn<string>(
                name: "GSM",
                table: "Inventory",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");
        }
    }
}
