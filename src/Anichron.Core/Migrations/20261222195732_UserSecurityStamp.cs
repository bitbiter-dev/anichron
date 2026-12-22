using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class UserSecurityStamp : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "SecurityStamp",
            table: "Users",
            type: "uuid",
            nullable: false,
            defaultValueSql: "gen_random_uuid()",
            comment: "An access token is accepted only while it carries this value. Renewed by every sign-out and every change to the password, admin or disabled state, which refuses every token issued before. A concurrency token, so two renewals cannot overwrite each other.");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "SecurityStamp",
            table: "Users");
    }
}
