using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PrintTrack.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesIdempotencyAndServicePrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "Sales",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ServicePrices",
                columns: table => new
                {
                    ServicePriceID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    ServiceType = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    OptionKey = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServicePrices", x => x.ServicePriceID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "ServicePrices",
                columns: new[] { "ServicePriceID", "IsActive", "OptionKey", "ServiceType", "UnitPrice" },
                values: new object[,]
                {
                    { 1, true, "Black & White", "Printing", 1.50m },
                    { 2, true, "Colored", "Printing", 2.50m },
                    { 3, true, "Black & White", "Photocopy", 0.50m },
                    { 4, true, "Colored", "Photocopy", 2.00m },
                    { 5, true, "Default", "Lamination", 5.00m }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sales_IdempotencyKey_ProcessedBy",
                table: "Sales",
                columns: new[] { "IdempotencyKey", "ProcessedBy" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServicePrices_ServiceType_OptionKey",
                table: "ServicePrices",
                columns: new[] { "ServiceType", "OptionKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServicePrices");

            migrationBuilder.DropIndex(
                name: "IX_Sales_IdempotencyKey_ProcessedBy",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "Sales");
        }
    }
}
