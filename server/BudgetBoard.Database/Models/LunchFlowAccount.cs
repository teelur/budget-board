namespace BudgetBoard.Database.Models;

public class LunchFlowAccount
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string SyncID { get; set; } = string.Empty;

    public string InstitutionName { get; set; } = string.Empty;

    /// <summary>
    /// URL or data string for the institution's logo.
    /// </summary>
    public string InstitutionLogo { get; set; } = string.Empty;

    public string Provider { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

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

    public Guid? LinkedAccountId { get; set; } = null;

    public Account? LinkedAccount { get; set; } = null;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
