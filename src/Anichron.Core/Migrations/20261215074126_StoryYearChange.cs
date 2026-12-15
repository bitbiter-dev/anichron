using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class StoryYearChange : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "StoryYearTransitionEnabled",
            table: "Users",
            newName: "StoryYearChangeEnabled");

        migrationBuilder.AlterColumn<bool>(
            name: "StoryYearChangeEnabled",
            table: "Users",
            type: "boolean",
            nullable: false,
            comment: "Whether the story pushes the next year group in when it moves to another year; off, it cuts. The UI also cuts under reduced motion.",
            oldClrType: typeof(bool),
            oldType: "boolean",
            oldComment: "Whether to show an animated year number overlay when the story viewer moves to a different year group.");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<bool>(
            name: "StoryYearChangeEnabled",
            table: "Users",
            type: "boolean",
            nullable: false,
            comment: "Whether to show an animated year number overlay when the story viewer moves to a different year group.",
            oldClrType: typeof(bool),
            oldType: "boolean",
            oldComment: "Whether the story pushes the next year group in when it moves to another year; off, it cuts. The UI also cuts under reduced motion.");

        migrationBuilder.RenameColumn(
            name: "StoryYearChangeEnabled",
            table: "Users",
            newName: "StoryYearTransitionEnabled");
    }
}
