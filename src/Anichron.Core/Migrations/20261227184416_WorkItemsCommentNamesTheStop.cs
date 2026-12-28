using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class WorkItemsCommentNamesTheStop : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterTable(
            name: "WorkItems",
            comment: "Durable work for the Worker, scheduled by Workers or requested by an admin. Only IWorkQueue inserts rows; the API's only other writes are an admin's cancel and a storage config's stop, and every other state change belongs to the Worker's executor. Delivery is at least once, so handlers start from scratch and converge.",
            oldComment: "Durable work for the Worker, scheduled by Workers or requested by an admin. Only IWorkQueue inserts rows; the API's only other write is an admin's cancel, and every other state change belongs to the Worker's executor. Delivery is at least once, so handlers start from scratch and converge.");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterTable(
            name: "WorkItems",
            comment: "Durable work for the Worker, scheduled by Workers or requested by an admin. Only IWorkQueue inserts rows; the API's only other write is an admin's cancel, and every other state change belongs to the Worker's executor. Delivery is at least once, so handlers start from scratch and converge.",
            oldComment: "Durable work for the Worker, scheduled by Workers or requested by an admin. Only IWorkQueue inserts rows; the API's only other writes are an admin's cancel and a storage config's stop, and every other state change belongs to the Worker's executor. Delivery is at least once, so handlers start from scratch and converge.");
    }
}
