namespace BudgetBoard.Database.Models;

public class InboxNotification
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; }

    public required string Type { get; set; }

    public required string Message { get; set; }

    public string? Details { get; set; }

    /// <summary>
    /// Optional structured transaction details serialized as JSON.
    /// </summary>
    public string? TransactionSummary { get; set; }

    public string? Link { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ReadAt { get; set; }
}
