namespace BudgetBoard.Database.Models;

public class NotificationDestination
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; }

    public required string Name { get; set; }

    public string Provider { get; set; } = NotificationDestinationProviders.Webhook;

    /// <summary>
    /// JSON-serialized provider configuration, including any destination credentials.
    /// </summary>
    public required string Configuration { get; set; }

    /// <summary>
    /// JSON-serialized event types subscribed to by this destination.
    /// </summary>
    public required string EventTypes { get; set; }

    public bool IncludeFinancialDetails { get; set; }

    /// <summary>
    /// Indicates whether this destination receives automatic notifications.
    /// </summary>
    public bool Enabled { get; set; } = true;
}
