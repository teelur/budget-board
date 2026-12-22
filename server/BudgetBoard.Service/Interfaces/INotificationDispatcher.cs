using BudgetBoard.Service.Models;

namespace BudgetBoard.Service.Interfaces;

public interface INotificationDispatcher
{
    Task<bool> HasEnabledDeliveryAsync(Guid userId, string eventType);

    Task<IReadOnlySet<string>> GetEnabledEventTypesAsync(
        Guid userId,
        IReadOnlyCollection<string> eventTypes
    );

    Task DispatchAsync(NotificationEvent notification);

    Task<bool> TryDispatchAsync(NotificationEvent notification);
}
