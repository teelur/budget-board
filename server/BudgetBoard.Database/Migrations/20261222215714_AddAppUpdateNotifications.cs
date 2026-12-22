using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetBoard.Database.Migrations;

/// <inheritdoc />
public partial class _20261222215714_AddAppUpdateNotifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Link",
            table: "InboxNotification",
            type: "text",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "AppUpdateNotificationState",
            columns: table => new
            {
                UserID = table.Column<Guid>(type: "uuid", nullable: false),
                Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                LatestVersion = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppUpdateNotificationState", x => new { x.UserID, x.Channel });
                table.ForeignKey(
                    name: "FK_AppUpdateNotificationState_User_UserID",
                    column: x => x.UserID,
                    principalTable: "User",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AppUpdateNotificationState");

        migrationBuilder.DropColumn(
            name: "Link",
            table: "InboxNotification");
    }
}
