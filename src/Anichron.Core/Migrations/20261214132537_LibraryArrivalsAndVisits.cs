using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class LibraryArrivalsAndVisits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Instant>(
                name: "ArrivedAt",
                table: "MediaAssets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("UPDATE \"MediaAssets\" SET \"ArrivedAt\" = now();");

            migrationBuilder.AlterColumn<Instant>(
                name: "ArrivedAt",
                table: "MediaAssets",
                type: "timestamp with time zone",
                nullable: false,
                comment: "When the row last entered its state, stamped by the Worker: inserted, took new content, restored or soft-deleted. A list in Settings badges what arrived after the user's last visit of it (LibraryVisits).",
                oldClrType: typeof(Instant),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "LibraryVisits",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false, comment: "The user who opened the list; a visit is never shared between users."),
                    List = table.Column<string>(type: "text", nullable: false, comment: "The list opened, a LibraryList name."),
                    VisitedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "When the user last opened the list; each opening moves it to the server's now.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LibraryVisits", x => new { x.UserId, x.List });
                    table.ForeignKey(
                        name: "FK_LibraryVisits_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "When the user last opened a list of their library. Settings badges the list when a row arrived after it (MediaAssets.ArrivedAt). Written by the API; deleted with the user.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LibraryVisits");

            migrationBuilder.DropColumn(
                name: "ArrivedAt",
                table: "MediaAssets");
        }
    }
}
