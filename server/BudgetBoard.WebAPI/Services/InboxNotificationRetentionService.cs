using BudgetBoard.Database.Data;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.WebAPI.Services;

public sealed class InboxNotificationRetentionService(UserDataContext context)
{
    public const int MaxNotificationsPerUser = 500;
    public const int RetentionDays = 90;

    public async Task PruneAsync(CancellationToken cancellationToken)
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-RetentionDays);
        await context.Database.ExecuteSqlAsync(
            $"DELETE FROM \"InboxNotification\" WHERE \"CreatedAt\" < {cutoff}",
            cancellationToken
        );

        await context.Database.ExecuteSqlAsync(
            $"""
            DELETE FROM "InboxNotification"
            WHERE "ID" IN (
                SELECT "ID"
                FROM (
                    SELECT
                        "ID",
                        ROW_NUMBER() OVER (
                            PARTITION BY "UserID"
                            ORDER BY "CreatedAt" DESC, "ID" DESC
                        ) AS "NotificationRank"
                    FROM "InboxNotification"
                ) ranked
                WHERE "NotificationRank" > {MaxNotificationsPerUser}
            )
            """,
            cancellationToken
        );
    }
}
