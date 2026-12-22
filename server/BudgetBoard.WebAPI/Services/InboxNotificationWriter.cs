using System.Text.Json;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.WebAPI.Services;

public sealed class InboxNotificationWriter(
    IServiceScopeFactory scopeFactory,
    InboxNotificationBroadcaster broadcaster
) : IInboxNotificationWriter
{
    public const int MaxNotificationsPerUser = 500;
    public const int RetentionDays = 90;

    public async Task WriteAsync(
        NotificationEvent notification,
        CancellationToken cancellationToken = default
    )
    {
        if (!NotificationEventTypes.All.Contains(notification.Type))
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
        var enabled = await InboxNotificationEligibility.GetEnabledEventTypesAsync(
            context,
            notification.UserId,
            [notification.Type],
            cancellationToken
        );
        if (!enabled.Contains(notification.Type))
        {
            return;
        }

        context.InboxNotifications.Add(
            new InboxNotification
            {
                UserID = notification.UserId,
                Type = notification.Type,
                Message = notification.Message,
                Details = notification.FinancialDetails,
                TransactionSummary =
                    notification.TransactionSummary is null
                        ? null
                        : JsonSerializer.Serialize(notification.TransactionSummary),
            }
        );
        await context.SaveChangesAsync(cancellationToken);
        await PruneAsync(context, notification.UserId, cancellationToken);
        broadcaster.Publish(notification.UserId);
    }

    private static async Task PruneAsync(
        UserDataContext context,
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-RetentionDays);
        var expired = await context
            .InboxNotifications.Where(item =>
                item.UserID == userId && item.CreatedAt < cutoff
            )
            .ToListAsync(cancellationToken);
        if (expired.Count > 0)
        {
            context.InboxNotifications.RemoveRange(expired);
        }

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
        await context.SaveChangesAsync(cancellationToken);
    }
}
