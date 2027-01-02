using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetBoard.Database.Migrations;

/// <inheritdoc />
public partial class NormalizeFixedValueText : Migration
{
    // These columns are now read as enums, so a value the enum does not know would fail to load.
    // Neither column was validated before, so correct the casing where that is all that is wrong.

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE "Transaction"
            SET "Source" = CASE lower("Source")
                WHEN 'simplefin' THEN 'SimpleFIN'
                WHEN 'lunchflow' THEN 'LunchFlow'
                ELSE 'Manual'
            END
            WHERE "Source" NOT IN ('Manual', 'SimpleFIN', 'LunchFlow');
            """
        );

        migrationBuilder.Sql(
            """
            UPDATE "Goal"
            SET "PayoffStrategy" = CASE
                WHEN lower("PayoffStrategy") IN ('snowball', 'avalanche') THEN lower("PayoffStrategy")
            END
            WHERE "PayoffStrategy" NOT IN ('snowball', 'avalanche');
            """
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
