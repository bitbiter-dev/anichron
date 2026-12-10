using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace Anichron.Core.Migrations
{
    /// <inheritdoc />
    public partial class SignInFailuresPerTypedName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FailedLoginAttempts",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "LockedUntil",
                table: "Users");

            migrationBuilder.CreateTable(
                name: "SignInFailures",
                columns: table => new
                {
                    NameHash = table.Column<byte[]>(type: "bytea", nullable: false, comment: "SHA-256 of the typed name, normalised as sign-in matches it: a fixed-length key whatever was typed, never the name in clear."),
                    Failures = table.Column<int>(type: "integer", nullable: false, comment: "Wrong tries since the count last started; at SignInTries.Allowed the name is in a cooldown."),
                    ExpiresAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "When the count starts again: the idle window after the last wrong try, or the cooldown's end.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SignInFailures", x => x.NameHash);
                },
                comment: "Wrong sign-in tries per typed name, whether or not an account has that name. Written only by the API, outside SaveChanges; a row is deleted once expired, on success and on a password reset.");

            migrationBuilder.CreateIndex(
                name: "IX_SignInFailures_ExpiresAt",
                table: "SignInFailures",
                column: "ExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SignInFailures");

            migrationBuilder.AddColumn<int>(
                name: "FailedLoginAttempts",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Instant>(
                name: "LockedUntil",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);
        }
    }
}
