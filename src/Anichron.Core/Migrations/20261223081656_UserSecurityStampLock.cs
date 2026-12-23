using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class UserSecurityStampLock : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<Guid>(
            name: "SecurityStamp",
            table: "Users",
            type: "uuid",
            nullable: false,
            defaultValueSql: "gen_random_uuid()",
            comment: "An access token is accepted only while it carries this value; renewing it refuses every older token (ADR 0031). Renewed only under a lock on the row, so two renewals cannot overwrite each other.",
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldDefaultValueSql: "gen_random_uuid()",
            oldComment: "An access token is accepted only while it carries this value; renewing it refuses every older token (ADR 0031). A concurrency token, so two renewals cannot overwrite each other.");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<Guid>(
            name: "SecurityStamp",
            table: "Users",
            type: "uuid",
            nullable: false,
            defaultValueSql: "gen_random_uuid()",
            comment: "An access token is accepted only while it carries this value; renewing it refuses every older token (ADR 0031). A concurrency token, so two renewals cannot overwrite each other.",
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldDefaultValueSql: "gen_random_uuid()",
            oldComment: "An access token is accepted only while it carries this value; renewing it refuses every older token (ADR 0031). Renewed only under a lock on the row, so two renewals cannot overwrite each other.");
    }
}
