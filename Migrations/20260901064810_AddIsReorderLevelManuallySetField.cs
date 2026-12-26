using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrintTrack.Migrations
{
    /// <inheritdoc />
    public partial class AddIsReorderLevelManuallySetField : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsReorderLevelManuallySet",
                table: "Inventory",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsReorderLevelManuallySet",
                table: "Inventory");
        }
    }
}
