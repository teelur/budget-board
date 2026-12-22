using BudgetBoard.Database.Data;
using BudgetBoard.Service.Models;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.WebAPI.Services;

internal static class InboxNotificationEligibility
{
    public static async Task<IReadOnlySet<string>> GetEnabledEventTypesAsync(
        UserDataContext context,
        Guid userId,
        IReadOnlyCollection<string> eventTypes,
        CancellationToken cancellationToken = default
    )
    {
        var enabled = eventTypes
            .Where(NotificationEventTypes.All.Contains)
            .ToHashSet(StringComparer.Ordinal);
        if (enabled.Count == 0)
        {
            return enabled;
        }

        var disabled = await context
            .DisabledInboxEvents.AsNoTracking()
            .Where(preference => preference.UserID == userId)
            .Select(preference => preference.EventType)
            .ToListAsync(cancellationToken);
        enabled.ExceptWith(disabled);
        return enabled;
    }
}
