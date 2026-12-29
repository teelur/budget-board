using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetBoard.Database.Migrations;

/// <inheritdoc />
public partial class _20261229042148_AddRecurringMatchDecisions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "RecurringLinkSource",
            table: "Transaction",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "RecurringRuleExclusion",
            columns: table => new
            {
                RecurringRuleID = table.Column<Guid>(type: "uuid", nullable: false),
                TransactionID = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RecurringRuleExclusion", x => new { x.RecurringRuleID, x.TransactionID });
                table.ForeignKey(
                    name: "FK_RecurringRuleExclusion_RecurringRule_RecurringRuleID",
                    column: x => x.RecurringRuleID,
                    principalTable: "RecurringRule",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RecurringRuleExclusion_Transaction_TransactionID",
                    column: x => x.TransactionID,
                    principalTable: "Transaction",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RecurringRuleExclusion_TransactionID",
            table: "RecurringRuleExclusion",
            column: "TransactionID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RecurringRuleExclusion");

        migrationBuilder.DropColumn(
            name: "RecurringLinkSource",
            table: "Transaction");
    }
}
