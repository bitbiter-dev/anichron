using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class WorkerStopsForAnAbandonedItem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AbandonedKind",
                table: "WorkerPresences",
                type: "text",
                nullable: true,
                comment: "WorkKind, as text, of the item the Worker stopped for at LastSeenAt because the item did not stop within the cancel grace; null otherwise. A snapshot, so it outlives the item. The next beat clears it.");

            migrationBuilder.AddColumn<string>(
                name: "AbandonedOwnerName",
                table: "WorkerPresences",
                type: "text",
                nullable: true,
                comment: "The username owning that item's storage config, a snapshot taken at the stop; null for an unscoped item or none. The next beat clears it.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AbandonedKind",
                table: "WorkerPresences");

            migrationBuilder.DropColumn(
                name: "AbandonedOwnerName",
                table: "WorkerPresences");
        }
    }
}
