using System.Text.Json;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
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
                Link = notification.Link,
                TransactionSummary =
                    notification.TransactionSummary is null
                        ? null
                        : JsonSerializer.Serialize(notification.TransactionSummary),
            }
        );
        await context.SaveChangesAsync(cancellationToken);
        broadcaster.Publish(notification.UserId);
    }
}
