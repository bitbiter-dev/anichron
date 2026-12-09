using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class StorageConfigDisabledAndRemoving : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "IsActive",
                table: "StorageConfigs",
                newName: "IsDisabled");

            migrationBuilder.Sql("UPDATE \"StorageConfigs\" SET \"IsDisabled\" = NOT \"IsDisabled\";");

            migrationBuilder.AlterColumn<bool>(
                name: "IsDisabled",
                table: "StorageConfigs",
                type: "boolean",
                nullable: false,
                comment: "Switched off by an admin: its assets show to no one, it is not crawled and no work is queued for it, but every row is kept until it is enabled again.",
                oldClrType: typeof(bool),
                oldType: "boolean");

            migrationBuilder.AddColumn<bool>(
                name: "IsRemoving",
                table: "StorageConfigs",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                comment: "An admin removed it while its work was running. The row is deleted, cascading, once no item of it runs.");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StorageConfigs_RemovingIsDisabled",
                table: "StorageConfigs",
                sql: "NOT \"IsRemoving\" OR \"IsDisabled\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StorageConfigs_RemovingIsDisabled",
                table: "StorageConfigs");

            migrationBuilder.DropColumn(
                name: "IsRemoving",
                table: "StorageConfigs");

            migrationBuilder.AlterColumn<bool>(
                name: "IsDisabled",
                table: "StorageConfigs",
                type: "boolean",
                nullable: false,
                oldClrType: typeof(bool),
                oldType: "boolean",
                oldComment: "Switched off by an admin: its assets show to no one, it is not crawled and no work is queued for it, but every row is kept until it is enabled again.");

            migrationBuilder.Sql("UPDATE \"StorageConfigs\" SET \"IsDisabled\" = NOT \"IsDisabled\";");

            migrationBuilder.RenameColumn(
                name: "IsDisabled",
                table: "StorageConfigs",
                newName: "IsActive");
        }
    }
}
