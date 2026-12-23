using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetBoard.Database.Migrations;

/// <inheritdoc />
public partial class _20261222000214_AddInboxNotifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DisabledInboxEvent",
            columns: table => new
            {
                UserID = table.Column<Guid>(type: "uuid", nullable: false),
                EventType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DisabledInboxEvent", x => new { x.UserID, x.EventType });
                table.ForeignKey(
                    name: "FK_DisabledInboxEvent_User_UserID",
                    column: x => x.UserID,
                    principalTable: "User",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "InboxNotification",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "uuid", nullable: false),
                UserID = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Message = table.Column<string>(type: "text", nullable: false),
                Details = table.Column<string>(type: "text", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InboxNotification", x => x.ID);
                table.ForeignKey(
                    name: "FK_InboxNotification_User_UserID",
                    column: x => x.UserID,
                    principalTable: "User",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_InboxNotification_UserID_CreatedAt_ID",
            table: "InboxNotification",
            columns: new[] { "UserID", "CreatedAt", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_InboxNotification_UserID_ReadAt",
            table: "InboxNotification",
            columns: new[] { "UserID", "ReadAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DisabledInboxEvent");

        migrationBuilder.DropTable(
            name: "InboxNotification");
    }
}
