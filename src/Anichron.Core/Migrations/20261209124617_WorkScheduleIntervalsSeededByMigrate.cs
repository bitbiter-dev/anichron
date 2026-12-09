using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class WorkScheduleIntervalsSeededByMigrate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterTable(
                name: "WorkScheduleIntervals",
                comment: "How often each periodic kind runs, one row per kind for every storage config alike. The migrate command inserts a missing row with the kind's default and keeps a stored one; only the API changes an interval, and every Worker reads them at each scheduler tick.",
                oldComment: "How often each periodic kind runs, one row per kind for every storage config alike. The migration seeds the rows; only the API changes an interval, and every Worker reads them at each scheduler tick.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterTable(
                name: "WorkScheduleIntervals",
                comment: "How often each periodic kind runs, one row per kind for every storage config alike. The migration seeds the rows; only the API changes an interval, and every Worker reads them at each scheduler tick.",
                oldComment: "How often each periodic kind runs, one row per kind for every storage config alike. The migrate command inserts a missing row with the kind's default and keeps a stored one; only the API changes an interval, and every Worker reads them at each scheduler tick.");
        }
    }
}
