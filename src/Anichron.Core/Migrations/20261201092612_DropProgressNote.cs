using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class DropProgressNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProgressNote",
                table: "WorkItems");

            migrationBuilder.AlterColumn<long>(
                name: "ProgressTotal",
                table: "WorkItems",
                type: "bigint",
                nullable: true,
                comment: "With ProgressDone, the latest progress snapshot (done, optional total), overwritten by each heartbeat; no history is kept.",
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<long>(
                name: "ProgressTotal",
                table: "WorkItems",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true,
                oldComment: "With ProgressDone, the latest progress snapshot (done, optional total), overwritten by each heartbeat; no history is kept.");

            migrationBuilder.AddColumn<string>(
                name: "ProgressNote",
                table: "WorkItems",
                type: "text",
                nullable: true,
                comment: "The latest progress snapshot (done, optional total, note), overwritten by each heartbeat; no history is kept.");
        }
    }
}
