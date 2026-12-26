using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrintTrack.Migrations
{
    /// <inheritdoc />
    public partial class AddProcessedByUserNavigation_FixedForExistingColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "ItemID",
                table: "SalesDetails",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "ServiceDetails",
                table: "SalesDetails",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ServiceType",
                table: "SalesDetails",
                type: "varchar(50)",
                maxLength: 50,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ServiceDetails",
                table: "SalesDetails");

            migrationBuilder.DropColumn(
                name: "ServiceType",
                table: "SalesDetails");

            migrationBuilder.AlterColumn<int>(
                name: "ItemID",
                table: "SalesDetails",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
