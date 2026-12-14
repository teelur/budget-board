using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetBoard.Database.Migrations;

/// <inheritdoc />
public partial class _20261213185138_AddGoalCategory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "CategoryID",
            table: "Goal",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Goal_CategoryID",
            table: "Goal",
            column: "CategoryID");

        migrationBuilder.AddForeignKey(
            name: "FK_Goal_TransactionCategory_CategoryID",
            table: "Goal",
            column: "CategoryID",
            principalTable: "TransactionCategory",
            principalColumn: "ID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Goal_TransactionCategory_CategoryID",
            table: "Goal");

        migrationBuilder.DropIndex(
            name: "IX_Goal_CategoryID",
            table: "Goal");

        migrationBuilder.DropColumn(
            name: "CategoryID",
            table: "Goal");
    }
}
