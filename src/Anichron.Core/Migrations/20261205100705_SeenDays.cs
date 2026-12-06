using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class SeenDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SeenDays",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false, comment: "The user who saw the day; seen is never shared between users."),
                    Date = table.Column<LocalDate>(type: "date", nullable: false, comment: "The day seen, the year included: the same day and month next year starts unseen."),
                    SeenAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "When the story first reached the day's last memory; a later watch keeps it.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeenDays", x => new { x.UserId, x.Date });
                    table.ForeignKey(
                        name: "FK_SeenDays_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "A calendar date whose On This Day the user played as a story up to its last memory. Written by the API when the story reaches that memory, never unset or pruned; deleted with the user.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SeenDays");
        }
    }
}
