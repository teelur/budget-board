using BudgetBoard.Service.Models;

namespace BudgetBoard.WebAPI.Services;

public interface IInboxNotificationWriter
{
    Task WriteAsync(NotificationEvent notification, CancellationToken cancellationToken = default);
}
