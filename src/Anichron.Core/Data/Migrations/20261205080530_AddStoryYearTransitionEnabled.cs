using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStoryYearTransitionEnabled : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "StoryYearTransitionEnabled",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: true,
                comment: "Whether to show an animated year number overlay when the story viewer moves to a different year group.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StoryYearTransitionEnabled",
                table: "Users");
        }
    }
}
