using System.Text.Json;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.WebAPI.Services;

public sealed class InboxNotificationService(
    UserDataContext context,
    InboxNotificationBroadcaster broadcaster
) : IInboxNotificationService
{
    public const int PageSize = 25;

    public async Task<InboxNotificationPageResponse> ReadAsync(
        Guid userId,
        DateTimeOffset? beforeTime,
        Guid? beforeId,
        CancellationToken cancellationToken
    )
    {
        var query = context.InboxNotifications.AsNoTracking().Where(item => item.UserID == userId);
        if (beforeTime is not null && beforeId is not null)
        {
            var time = beforeTime.Value.ToUniversalTime();
            var id = beforeId.Value;
            query = query.Where(item =>
                item.CreatedAt < time || (item.CreatedAt == time && item.ID.CompareTo(id) < 0)
            );
        }

        var storedItems = await query
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.ID)
            .Take(PageSize + 1)
            .ToListAsync(cancellationToken);
        var items = storedItems
            .Select(item => new InboxNotificationResponse(
                item.ID,
                item.Type,
                item.Message,
                item.Details,
                DeserializeTransactionSummary(item.TransactionSummary),
                item.CreatedAt,
                item.ReadAt,
                item.Link
            ))
            .ToList();
        return new InboxNotificationPageResponse(
            items.Take(PageSize).ToArray(),
            items.Count > PageSize
        );
    }

    public Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken) =>
        context.InboxNotifications.CountAsync(
            item => item.UserID == userId && item.ReadAt == null,
            cancellationToken
        );

    public async Task MarkReadAsync(Guid userId, Guid[]? ids, CancellationToken cancellationToken)
    {
        var query = context.InboxNotifications.Where(item =>
            item.UserID == userId && item.ReadAt == null
        );
        if (ids is not null)
        {
            query = query.Where(item => ids.Contains(item.ID));
        }

        var now = DateTimeOffset.UtcNow;
        var updated = await query.ExecuteUpdateAsync(
            setters => setters.SetProperty(item => item.ReadAt, now),
            cancellationToken
        );
        if (updated > 0)
        {
            broadcaster.Publish(userId);
        }
    }

    public async Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var deleted = await context
            .InboxNotifications.Where(item => item.UserID == userId && item.ID == id)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted > 0)
        {
            broadcaster.Publish(userId);
        }
        return deleted > 0;
    }

    public async Task DeleteAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        var deleted = await context
            .InboxNotifications.Where(item => item.UserID == userId)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted > 0)
        {
            broadcaster.Publish(userId);
        }
    }

    public async Task<InboxPreferencesResponse> ReadPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        var enabled = await InboxNotificationEligibility.GetEnabledEventTypesAsync(
            context,
            userId,
            NotificationEventTypes.All.ToArray(),
            cancellationToken
        );
        return new InboxPreferencesResponse(
            NotificationEventTypes.All.Where(enabled.Contains).ToArray()
        );
    }

    public async Task SetPreferencesAsync(
        Guid userId,
        string[] enabledEventTypes,
        CancellationToken cancellationToken
    )
    {
        var enabled = enabledEventTypes.ToHashSet(StringComparer.Ordinal);
        var existing = await context
            .DisabledInboxEvents.Where(preference => preference.UserID == userId)
            .ToListAsync(cancellationToken);
        context.DisabledInboxEvents.RemoveRange(
            existing.Where(preference => enabled.Contains(preference.EventType))
        );
        var existingTypes = existing
            .Select(preference => preference.EventType)
            .ToHashSet(StringComparer.Ordinal);
        context.DisabledInboxEvents.AddRange(
            NotificationEventTypes
                .All.Where(type => !enabled.Contains(type) && !existingTypes.Contains(type))
                .Select(type => new DisabledInboxEvent { UserID = userId, EventType = type })
        );
        await context.SaveChangesAsync(cancellationToken);
    }

    private static NotificationTransactionSummary? DeserializeTransactionSummary(
        string? transactionSummary
    )
    {
        if (transactionSummary is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<NotificationTransactionSummary>(transactionSummary);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
