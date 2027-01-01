using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetBoard.Database.Migrations;

/// <inheritdoc />
public partial class MoveAutoCategorizerModelToTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AutoCategorizerModel",
            columns: table => new
            {
                UserID = table.Column<Guid>(type: "uuid", nullable: false),
                Data = table.Column<byte[]>(type: "bytea", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AutoCategorizerModel", x => x.UserID);
                table.ForeignKey(
                    name: "FK_AutoCategorizerModel_User_UserID",
                    column: x => x.UserID,
                    principalTable: "User",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade
                );
            }
        );

        // Copy the models that still exist. Some settings can point at a missing large object.
        migrationBuilder.Sql(
            """
            INSERT INTO "AutoCategorizerModel" ("UserID", "Data")
            SELECT settings."UserID", lo_get(settings."AutoCategorizerModelOID"::oid)
            FROM "UserSettings" AS settings
            WHERE EXISTS (
                SELECT 1 FROM pg_largeobject_metadata AS large_object
                WHERE large_object.oid = settings."AutoCategorizerModelOID"::oid
            );
            """
        );

        // A training date is now what marks a user as having a model.
        migrationBuilder.Sql(
            """
            UPDATE "UserSettings"
            SET "AutoCategorizerLastTrained" = COALESCE("AutoCategorizerLastTrained", CURRENT_DATE)
            WHERE "UserID" IN (SELECT "UserID" FROM "AutoCategorizerModel");

            UPDATE "UserSettings"
            SET "EnableAutoCategorizer" = FALSE,
                "AutoCategorizerLastTrained" = NULL,
                "AutoCategorizerModelStartDate" = NULL,
                "AutoCategorizerModelEndDate" = NULL
            WHERE "UserID" NOT IN (SELECT "UserID" FROM "AutoCategorizerModel");
            """
        );

        // Remove only the large objects that settings point at. Others may not be ours.
        migrationBuilder.Sql(
            """
            SELECT lo_unlink(large_object.oid)
            FROM pg_largeobject_metadata AS large_object
            WHERE large_object.oid IN (
                SELECT "AutoCategorizerModelOID"::oid FROM "UserSettings"
                WHERE "AutoCategorizerModelOID" IS NOT NULL
            );
            """
        );

        migrationBuilder.DropColumn(name: "AutoCategorizerModelOID", table: "UserSettings");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "AutoCategorizerModelOID",
            table: "UserSettings",
            type: "bigint",
            nullable: true
        );

        migrationBuilder.Sql(
            """
            UPDATE "UserSettings" AS settings
            SET "AutoCategorizerModelOID" = lo_from_bytea(0, model."Data")::bigint
            FROM "AutoCategorizerModel" AS model
            WHERE model."UserID" = settings."UserID";
            """
        );

        migrationBuilder.DropTable(name: "AutoCategorizerModel");
    }
}
