namespace BudgetBoard.Database.Models;

public static class NotificationDestinationProviders
{
    public const string Webhook = "webhook";
    public const string Ntfy = "ntfy";
    public const string Discord = "discord";

    public static readonly IReadOnlySet<string> All = new HashSet<string>
    {
        Webhook,
        Ntfy,
        Discord,
    };
}
