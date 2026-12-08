using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class WorkScheduleIntervals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WorkScheduleIntervals",
                columns: table => new
                {
                    Kind = table.Column<string>(type: "text", nullable: false, comment: "WorkKind, persisted as text, as in WorkItems.Kind."),
                    IntervalHours = table.Column<int>(type: "integer", nullable: false, comment: "Whole hours from a schedule's last finish until it is due again. No schedule can be switched off.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkScheduleIntervals", x => x.Kind);
                    table.CheckConstraint("CK_WorkScheduleIntervals_IntervalHours", "\"IntervalHours\" BETWEEN 1 AND 743");
                },
                comment: "How often each periodic kind runs, one row per kind for every storage config alike. The migration seeds the rows; only the API changes an interval, and every Worker reads them at each scheduler tick.");

            migrationBuilder.InsertData(
                table: "WorkScheduleIntervals",
                columns: new[] { "Kind", "IntervalHours" },
                values: new object[,]
                {
                    { "BurstDetection", 4 },
                    { "CompactPreview", 4 },
                    { "Crawl", 4 },
                    { "TokenCleanup", 24 },
                    { "WorkItemRetention", 24 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorkScheduleIntervals");
        }
    }
}
