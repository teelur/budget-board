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
        var expired = await context
            .InboxNotifications.Where(item => item.CreatedAt < cutoff)
            .ToListAsync(cancellationToken);
        if (expired.Count > 0)
        {
            context.InboxNotifications.RemoveRange(expired);
            await context.SaveChangesAsync(cancellationToken);
        }

        var userIds = await context
            .InboxNotifications.Select(item => item.UserID)
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var userId in userIds)
        {
            var excessIds = await context
                .InboxNotifications.Where(item => item.UserID == userId)
                .OrderByDescending(item => item.CreatedAt)
                .ThenByDescending(item => item.ID)
                .Skip(MaxNotificationsPerUser)
                .Select(item => item.ID)
                .ToListAsync(cancellationToken);
            if (excessIds.Count > 0)
            {
                var excess = await context
                    .InboxNotifications.Where(item =>
                        item.UserID == userId && excessIds.Contains(item.ID)
                    )
                    .ToListAsync(cancellationToken);
                context.InboxNotifications.RemoveRange(excess);
            }
        }
        await context.SaveChangesAsync(cancellationToken);
    }
}
