namespace BudgetBoard.Database.Models;

public class SimpleFinAccount
{
    public Guid ID { get; set; } = Guid.NewGuid();

    /// <summary>
    /// SimpleFIN's ID for the account, unique within its organization.
    /// </summary>
    public string SyncID { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// ISO 4217 code for standard currencies.
    /// </summary>
    public string Currency { get; set; } = string.Empty;

    public decimal Balance { get; set; } = 0;

    /// <summary>
    /// When the balance was set, in Unix seconds.
    /// </summary>
    public int BalanceDate { get; set; } = (int)DateTimeOffset.UnixEpoch.ToUnixTimeSeconds();

    public DateTime? LastSync { get; set; } = null;

    /// <summary>
    /// The first date from which transactions will be synchronized; null to sync all.
    /// </summary>
    public DateOnly? SyncStartDate { get; set; } = null;

    public Guid? OrganizationId { get; set; } = null;

    public SimpleFinOrganization? Organization { get; set; } = null;

    public Guid? LinkedAccountId { get; set; } = null;

    public Account? LinkedAccount { get; set; } = null;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
