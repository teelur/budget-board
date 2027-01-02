using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetBoard.Database.Migrations;

/// <inheritdoc />
public partial class AddValueConstraintsToModel : Migration
{
    // Earlier migrations already created these check constraints with hand-written SQL. This one
    // only records them in the model snapshot, so there is nothing to change in the database.

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) { }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
