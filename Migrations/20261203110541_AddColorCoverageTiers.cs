using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PrintTrack.Migrations
{
    /// <inheritdoc />
    public partial class AddColorCoverageTiers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 1,
                column: "UnitPrice",
                value: 3.00m);

            migrationBuilder.UpdateData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 2,
                column: "IsActive",
                value: false);

            migrationBuilder.UpdateData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 3,
                column: "UnitPrice",
                value: 2.00m);

            migrationBuilder.UpdateData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 4,
                column: "IsActive",
                value: false);

            migrationBuilder.InsertData(
                table: "ServicePrices",
                columns: new[] { "ServicePriceID", "IsActive", "OptionKey", "ServiceType", "UnitPrice" },
                values: new object[,]
                {
                    { 6, true, "Colored - Low", "Printing", 5.00m },
                    { 7, true, "Colored - Medium", "Printing", 10.00m },
                    { 8, true, "Colored - Full", "Printing", 15.00m },
                    { 9, true, "Colored - Low", "Photocopy", 5.00m },
                    { 10, true, "Colored - Medium", "Photocopy", 10.00m },
                    { 11, true, "Colored - Full", "Photocopy", 15.00m }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 6);

            migrationBuilder.DeleteData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 7);

            migrationBuilder.DeleteData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 8);

            migrationBuilder.DeleteData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 9);

            migrationBuilder.DeleteData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 10);

            migrationBuilder.DeleteData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 11);

            migrationBuilder.UpdateData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 1,
                column: "UnitPrice",
                value: 1.50m);

            migrationBuilder.UpdateData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 2,
                column: "IsActive",
                value: true);

            migrationBuilder.UpdateData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 3,
                column: "UnitPrice",
                value: 0.50m);

            migrationBuilder.UpdateData(
                table: "ServicePrices",
                keyColumn: "ServicePriceID",
                keyValue: 4,
                column: "IsActive",
                value: true);
        }
    }
}
