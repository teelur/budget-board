namespace BudgetBoard.Database.Models;

[LowercaseText]
public enum NotificationDestinationProvider
{
    Webhook,
    Ntfy,
    Discord,
}
