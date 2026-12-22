namespace BudgetBoard.Database.Models;

/// <summary>
/// Represents a notification in a user's in-app inbox.
/// </summary>
public class InboxNotification
{
    /// <summary>
    /// Unique identifier for the notification.
    /// </summary>
    public Guid ID { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Identifier for the user who owns the notification.
    /// </summary>
    public required Guid UserID { get; set; }

    /// <summary>
    /// Reference to the owning user.
    /// </summary>
    public ApplicationUser? User { get; set; }

    /// <summary>
    /// Event type that generated the notification.
    /// </summary>
    public required string Type { get; set; }

    /// <summary>
    /// Message shown for the notification.
    /// </summary>
    public required string Message { get; set; }

    /// <summary>
    /// Optional additional details associated with the notification.
    /// </summary>
    public string? Details { get; set; }

    /// <summary>
    /// Optional structured transaction details serialized as JSON.
    /// </summary>
    public string? TransactionSummary { get; set; }

    /// <summary>Optional link associated with the notification.</summary>
    public string? Link { get; set; }

    /// <summary>
    /// UTC time when the notification was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// UTC time when the notification was read, or null if it is unread.
    /// </summary>
    public DateTimeOffset? ReadAt { get; set; }
}
