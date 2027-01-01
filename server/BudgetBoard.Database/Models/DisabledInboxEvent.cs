namespace BudgetBoard.Database.Models;

/// <summary>
/// Represents an event type disabled for a user's in-app notifications.
/// </summary>
public class DisabledInboxEvent
{
    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; }

    public required string EventType { get; set; }
}
