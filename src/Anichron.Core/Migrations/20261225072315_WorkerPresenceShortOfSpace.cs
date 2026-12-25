using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class WorkerPresenceShortOfSpace : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "ShortOfSpaceFreeBytes",
            table: "WorkerPresences",
            type: "bigint",
            nullable: true,
            comment: "The proxy disk's free bytes at the last beat, while no more than this Worker's reserve was free; null while there is enough, or when the measurement failed. Only the Worker knows its reserve, so it applies the rule and the API reads the outcome. Read only while the Worker runs.");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ShortOfSpaceFreeBytes",
            table: "WorkerPresences");
    }
}
