using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class UserGlass : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Glass_Blur",
            table: "Users",
            type: "integer",
            nullable: true,
            comment: "The backdrop blur of the UI's glass, in px. Null in both Glass columns follows the UI's default.");

        migrationBuilder.AddColumn<decimal>(
            name: "Glass_Opacity",
            table: "Users",
            type: "numeric(3,2)",
            nullable: true,
            comment: "The opacity of the UI's glass surfaces. Null in both Glass columns follows the UI's default.");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Glass_Blur",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "Glass_Opacity",
            table: "Users");
    }
}
