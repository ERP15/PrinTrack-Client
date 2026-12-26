using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrintTrack.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleApprovalStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovalStatus",
                table: "Sales",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Pending")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "Sales",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ApprovedByUserId",
                table: "Sales",
                type: "int",
                nullable: true);

            // Backfill any already-voided sales as 'Voided' and ensure remaining rows default to 'Pending'
            migrationBuilder.Sql(@"
UPDATE `Sales` s
INNER JOIN `SaleReversals` r ON s.`SaleID` = r.`OriginalSaleID`
SET s.`ApprovalStatus` = 'Voided';");

            migrationBuilder.Sql(@"
UPDATE `Sales`
SET `ApprovalStatus` = 'Pending'
WHERE `ApprovalStatus` = '' OR `ApprovalStatus` IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_Sales_ApprovalStatus",
                table: "Sales",
                column: "ApprovalStatus");

            migrationBuilder.CreateIndex(
                name: "IX_Sales_ApprovedByUserId",
                table: "Sales",
                column: "ApprovedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Sales_Users_ApprovedByUserId",
                table: "Sales",
                column: "ApprovedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sales_Users_ApprovedByUserId",
                table: "Sales");

            migrationBuilder.DropIndex(
                name: "IX_Sales_ApprovalStatus",
                table: "Sales");

            migrationBuilder.DropIndex(
                name: "IX_Sales_ApprovedByUserId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "ApprovedByUserId",
                table: "Sales");
        }
    }
}
