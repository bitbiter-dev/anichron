using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class SignInTriesCountedBeforeTheirCheck : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterTable(
            name: "SignInFailures",
            comment: "Sign-in tries per typed name, each counted before its check, whether or not an account has that name. Written only by the API, outside SaveChanges; a row is deleted once expired, on success and on a password reset.",
            oldComment: "Wrong sign-in tries per typed name, whether or not an account has that name. Written only by the API, outside SaveChanges; a row is deleted once expired, on success and on a password reset.");

        migrationBuilder.AlterColumn<int>(
            name: "Failures",
            table: "SignInFailures",
            type: "integer",
            nullable: false,
            comment: "Tries since the count last started; at SignInTries.Allowed the name is in a cooldown, and a later try is not checked.",
            oldClrType: typeof(int),
            oldType: "integer",
            oldComment: "Wrong tries since the count last started; at SignInTries.Allowed the name is in a cooldown.");

        migrationBuilder.AlterColumn<Instant>(
            name: "ExpiresAt",
            table: "SignInFailures",
            type: "timestamp with time zone",
            nullable: false,
            comment: "When the count starts again: the idle window after the last try, or the cooldown's end.",
            oldClrType: typeof(Instant),
            oldType: "timestamp with time zone",
            oldComment: "When the count starts again: the idle window after the last wrong try, or the cooldown's end.");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterTable(
            name: "SignInFailures",
            comment: "Wrong sign-in tries per typed name, whether or not an account has that name. Written only by the API, outside SaveChanges; a row is deleted once expired, on success and on a password reset.",
            oldComment: "Sign-in tries per typed name, each counted before its check, whether or not an account has that name. Written only by the API, outside SaveChanges; a row is deleted once expired, on success and on a password reset.");

        migrationBuilder.AlterColumn<int>(
            name: "Failures",
            table: "SignInFailures",
            type: "integer",
            nullable: false,
            comment: "Wrong tries since the count last started; at SignInTries.Allowed the name is in a cooldown.",
            oldClrType: typeof(int),
            oldType: "integer",
            oldComment: "Tries since the count last started; at SignInTries.Allowed the name is in a cooldown, and a later try is not checked.");

        migrationBuilder.AlterColumn<Instant>(
            name: "ExpiresAt",
            table: "SignInFailures",
            type: "timestamp with time zone",
            nullable: false,
            comment: "When the count starts again: the idle window after the last wrong try, or the cooldown's end.",
            oldClrType: typeof(Instant),
            oldType: "timestamp with time zone",
            oldComment: "When the count starts again: the idle window after the last try, or the cooldown's end.");
    }
}
