using BudgetBoard.WebAPI.Models;

namespace BudgetBoard.WebAPI.Services;

public interface IInboxNotificationService
{
    Task<InboxNotificationPageResponse> ReadAsync(
        Guid userId,
        DateTimeOffset? beforeTime,
        Guid? beforeId,
        CancellationToken cancellationToken
    );

    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken);
    Task MarkReadAsync(Guid userId, Guid[]? ids, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken);
    Task DeleteAllAsync(Guid userId, CancellationToken cancellationToken);
    Task<InboxPreferencesResponse> ReadPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken
    );
    Task SetPreferencesAsync(
        Guid userId,
        string[] enabledEventTypes,
        CancellationToken cancellationToken
    );
}
