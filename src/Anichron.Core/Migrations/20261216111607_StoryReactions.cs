using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class StoryReactions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "StoryReactionsEnabled",
            table: "Users",
            type: "boolean",
            nullable: false,
            defaultValue: true,
            comment: "Whether starring, liking and hiding a memory play their flourishes, and hide waits for its own; off, only the colour changes and hide acts at once. The UI also skips them under reduced motion.");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "StoryReactionsEnabled",
            table: "Users");
    }
}
