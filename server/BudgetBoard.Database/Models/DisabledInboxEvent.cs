namespace BudgetBoard.Database.Models;

/// <summary>
/// Represents an event type disabled for a user's in-app notifications.
/// </summary>
public class DisabledInboxEvent
{
    /// <summary>
    /// Identifier for the user who owns this preference.
    /// </summary>
    public required Guid UserID { get; set; }

    /// <summary>
    /// Reference to the owning user.
    /// </summary>
    public ApplicationUser? User { get; set; }

    /// <summary>
    /// Notification event type disabled for the user.
    /// </summary>
    public required string EventType { get; set; }
}
