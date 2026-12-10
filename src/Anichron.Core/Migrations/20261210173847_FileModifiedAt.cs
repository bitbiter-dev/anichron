using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class FileModifiedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Instant>(
                name: "FileModifiedAt",
                table: "MediaAssets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("UPDATE \"MediaAssets\" SET \"FileModifiedAt\" = \"LastSeenInStorage\";");

            migrationBuilder.AlterColumn<Instant>(
                name: "FileModifiedAt",
                table: "MediaAssets",
                type: "timestamp with time zone",
                nullable: false,
                comment: "The file's last-modified time as a crawl last saw it, rewritten when a crawl sees another. Orders the Undated section only: never a capture date, and never read by On This Day or burst detection (ADR 0015).",
                oldClrType: typeof(Instant),
                oldType: "timestamp with time zone",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FileModifiedAt",
                table: "MediaAssets");
        }
    }
}
