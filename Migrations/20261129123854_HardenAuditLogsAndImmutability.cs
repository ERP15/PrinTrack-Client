using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrintTrack.Migrations
{
    /// <inheritdoc />
    public partial class HardenAuditLogsAndImmutability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Ensure existing immutability triggers (if any) are removed during schema migration
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS `trg_activitylogs_prevent_update`;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS `trg_activitylogs_prevent_delete`;");

            // Drop any existing foreign key on activitylogs(Id) regardless of constraint name
            // (handles both EF-generated FK_activitylogs_Users_Id and MySQL-generated activitylogs_ibfk_1)
            migrationBuilder.Sql(@"
SET @fk_name = (
    SELECT CONSTRAINT_NAME
    FROM information_schema.KEY_COLUMN_USAGE
    WHERE TABLE_SCHEMA = DATABASE()
      AND TABLE_NAME = 'activitylogs'
      AND COLUMN_NAME = 'Id'
      AND REFERENCED_TABLE_NAME IS NOT NULL
    LIMIT 1
);
SET @drop_fk_sql = IF(
    @fk_name IS NOT NULL,
    CONCAT('ALTER TABLE `activitylogs` DROP FOREIGN KEY `', @fk_name, '`'),
    'SELECT 1'
);
PREPARE stmt FROM @drop_fk_sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;");

            // Ensure Id column allows NULL so ON DELETE SET NULL preserves historical audit logs
            migrationBuilder.Sql("ALTER TABLE `activitylogs` MODIFY COLUMN `Id` int NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "Action",
                table: "activitylogs",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "longtext",
                oldNullable: true)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "AfterValues",
                table: "activitylogs",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "BeforeValues",
                table: "activitylogs",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "EntityId",
                table: "activitylogs",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "EntityType",
                table: "activitylogs",
                type: "varchar(60)",
                maxLength: 60,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "activitylogs",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "Username",
                table: "activitylogs",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_activitylogs_DateTime",
                table: "activitylogs",
                column: "DateTime");

            migrationBuilder.CreateIndex(
                name: "IX_activitylogs_EntityType",
                table: "activitylogs",
                column: "EntityType");

            // Preserve actor username snapshot on existing historical logs before triggers are installed
            migrationBuilder.Sql(@"
UPDATE `activitylogs` a
INNER JOIN `Users` u ON a.`Id` = u.`Id`
SET a.`Username` = u.`username`
WHERE a.`Username` IS NULL;");

            migrationBuilder.AddForeignKey(
                name: "FK_activitylogs_Users_Id",
                table: "activitylogs",
                column: "Id",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Database-level immutability triggers to block UPDATE and DELETE on existing audit records.
            // Note: In MySQL InnoDB, FK ON DELETE SET NULL does not fire BEFORE UPDATE triggers,
            // so deleting a user preserves their audit records with Id = NULL and intact Username snapshot.
            migrationBuilder.Sql(@"
CREATE TRIGGER `trg_activitylogs_prevent_update`
BEFORE UPDATE ON `activitylogs`
FOR EACH ROW
SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Audit logs are immutable and cannot be modified.';");

            migrationBuilder.Sql(@"
CREATE TRIGGER `trg_activitylogs_prevent_delete`
BEFORE DELETE ON `activitylogs`
FOR EACH ROW
SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Audit logs are immutable and cannot be deleted.';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS `trg_activitylogs_prevent_update`;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS `trg_activitylogs_prevent_delete`;");

            migrationBuilder.DropForeignKey(
                name: "FK_activitylogs_Users_Id",
                table: "activitylogs");

            migrationBuilder.DropIndex(
                name: "IX_activitylogs_DateTime",
                table: "activitylogs");

            migrationBuilder.DropIndex(
                name: "IX_activitylogs_EntityType",
                table: "activitylogs");

            migrationBuilder.DropColumn(
                name: "AfterValues",
                table: "activitylogs");

            migrationBuilder.DropColumn(
                name: "BeforeValues",
                table: "activitylogs");

            migrationBuilder.DropColumn(
                name: "EntityId",
                table: "activitylogs");

            migrationBuilder.DropColumn(
                name: "EntityType",
                table: "activitylogs");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "activitylogs");

            migrationBuilder.DropColumn(
                name: "Username",
                table: "activitylogs");

            migrationBuilder.AlterColumn<string>(
                name: "Action",
                table: "activitylogs",
                type: "longtext",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(255)",
                oldMaxLength: 255,
                oldNullable: true)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddForeignKey(
                name: "FK_activitylogs_Users_Id",
                table: "activitylogs",
                column: "Id",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
