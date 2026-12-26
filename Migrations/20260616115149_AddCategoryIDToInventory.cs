using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrintTrack.Migrations
{
    /// <inheritdoc />
    public partial class AddCategoryIDToInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GSM",
                table: "Inventory",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GSM",
                table: "Inventory");
        }
    }
}
