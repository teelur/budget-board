using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetBoard.Database.Migrations;

/// <inheritdoc />
public partial class _20261130023939_ConsumeExternalProvisioningNonces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ConsumedExternalProvisioningNonce",
            columns: table => new
            {
                NonceHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ConsumedExternalProvisioningNonce", x => x.NonceHash);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ConsumedExternalProvisioningNonce_ExpiresAt",
            table: "ConsumedExternalProvisioningNonce",
            column: "ExpiresAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ConsumedExternalProvisioningNonce");
    }
}
