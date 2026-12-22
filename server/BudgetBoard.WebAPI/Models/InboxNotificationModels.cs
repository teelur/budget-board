using BudgetBoard.Service.Models;

namespace BudgetBoard.WebAPI.Models;

/// <summary>One notification belonging to the current user.</summary>
public sealed record InboxNotificationResponse(
    Guid Id,
    string Type,
    string Message,
    string? Details,
    NotificationTransactionSummary? TransactionSummary,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt,
    string? Link = null
);

/// <summary>A page of notifications and a cursor for older notifications.</summary>
public sealed record InboxNotificationPageResponse(
    IReadOnlyList<InboxNotificationResponse> Items,
    bool HasMore
);

/// <summary>The current user's unread notification count.</summary>
public sealed record InboxUnreadCountResponse(int Count);

/// <summary>Notification identifiers to mark as read.</summary>
public sealed record InboxReadRequest(Guid[]? Ids);

/// <summary>Event types enabled for the current user's inbox.</summary>
public sealed record InboxPreferencesResponse(IReadOnlyCollection<string> EnabledEventTypes);

/// <summary>The complete set of event types to enable for the inbox.</summary>
public sealed record InboxPreferencesRequest(string[]? EnabledEventTypes);
