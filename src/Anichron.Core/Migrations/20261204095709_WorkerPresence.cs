using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class WorkerPresence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WorkerPresences",
                columns: table => new
                {
                    Name = table.Column<string>(type: "text", nullable: false, comment: "The Worker's claimant name, as in WorkItems.ClaimedBy: its user, or * for every user, at its host."),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true, comment: "The user whose storage configs the Worker serves; null for every user's. Deleting the user deletes the row: the Worker's beats then fail, it still claims unscoped items until it stops, and it refuses to start again."),
                    StartedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "When the Worker's process started."),
                    LastSeenAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "The Worker's last beat, or its graceful stop."),
                    ExpiresAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "The Worker counts as running until then: a lease past its last beat, or its graceful stop.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkerPresences", x => x.Name);
                    table.ForeignKey(
                        name: "FK_WorkerPresences_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "A Worker and the users it serves, refreshed on every poll. Written only by the Worker; the API reads it. WorkItemRetention deletes a row expired for longer than the retention.");

            migrationBuilder.CreateIndex(
                name: "IX_WorkerPresences_UserId",
                table: "WorkerPresences",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorkerPresences");
        }
    }
}
