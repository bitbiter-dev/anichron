using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class DropWorkerStartedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StartedAt",
                table: "WorkerPresences");

            migrationBuilder.AlterColumn<string>(
                name: "ClaimedBy",
                table: "WorkItems",
                type: "text",
                nullable: true,
                comment: "The claiming Worker's name from WorkerName.Of: its user, or * for every user, at its host. Matches WorkerPresences.Name, which names the Worker's current item.",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true,
                oldComment: "The claiming Worker for display: its WORKER__USER or 'all', then its host name.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ClaimedBy",
                table: "WorkItems",
                type: "text",
                nullable: true,
                comment: "The claiming Worker for display: its WORKER__USER or 'all', then its host name.",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true,
                oldComment: "The claiming Worker's name from WorkerName.Of: its user, or * for every user, at its host. Matches WorkerPresences.Name, which names the Worker's current item.");

            migrationBuilder.AddColumn<Instant>(
                name: "StartedAt",
                table: "WorkerPresences",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: NodaTime.Instant.FromUnixTimeTicks(0L),
                comment: "When the Worker's process started.");
        }
    }
}
