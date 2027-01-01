namespace BudgetBoard.Database.Models;

public class SimpleFinOrganization
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public string? Domain { get; set; } = null;

    public string SimpleFinUrl { get; set; } = string.Empty;

    public string? Name { get; set; } = null;

    public string? Url { get; set; } = null;

    /// <summary>
    /// Optional ID for the financial institution.
    /// The ID must be unique per SimpleFIN server, but it is not guaranteed that IDs are globally unique.
    /// Prefer domain as a globally unique ID for each institution
    /// </summary>
    public string? SyncID { get; set; } = null;

    public ICollection<SimpleFinAccount> Accounts { get; set; } = [];

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
