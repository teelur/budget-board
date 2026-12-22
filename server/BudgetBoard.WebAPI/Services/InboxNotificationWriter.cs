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
        if (
            await context
                .DisabledInboxEvents.AsNoTracking()
                .AnyAsync(
                    preference =>
                        preference.UserID == notification.UserId
                        && preference.EventType == notification.Type,
                    cancellationToken
                )
        )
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
            }
        );
        await context.SaveChangesAsync(cancellationToken);
        broadcaster.Publish(notification.UserId);
    }
}
