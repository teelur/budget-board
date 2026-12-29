using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetBoard.Database.Migrations;

/// <inheritdoc />
public partial class _20261229150806_AddRecurringPaymentTracking : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "RecurringRemindersCoveredThrough",
            table: "User",
            type: "date",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "RecurringRuleSkip",
            columns: table => new
            {
                RecurringRuleID = table.Column<Guid>(type: "uuid", nullable: false),
                DueDate = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RecurringRuleSkip", x => new { x.RecurringRuleID, x.DueDate });
                table.ForeignKey(
                    name: "FK_RecurringRuleSkip_RecurringRule_RecurringRuleID",
                    column: x => x.RecurringRuleID,
                    principalTable: "RecurringRule",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RecurringRuleSkip");

        migrationBuilder.DropColumn(
            name: "RecurringRemindersCoveredThrough",
            table: "User");
    }
}
