using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class UserWithoutStoryOpening : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "StoryOpeningEnabled",
            table: "Users");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "StoryOpeningEnabled",
            table: "Users",
            type: "boolean",
            nullable: false,
            defaultValue: true,
            comment: "Whether a story tapped on Home pops out of its thumbnail and shrinks back into it; off, it fades. The UI also fades under reduced motion.");
    }
}
