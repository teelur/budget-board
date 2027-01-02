namespace BudgetBoard.Database.Models;

public class Account : ISoftDeletable
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public required Guid InstitutionID { get; set; }

    public Institution? Institution { get; set; } = null;

    public string Type { get; set; } = string.Empty;

    public bool HideTransactions { get; set; } = false;

    public bool HideAccount { get; set; } = false;

    public DateTime? Deleted { get; set; } = null;

    public int Index { get; set; } = 0;

    public decimal InterestRate { get; set; } = 0.0M;

    /// <summary>
    /// One of the AccountSource values.
    /// </summary>
    public AccountSource Source { get; set; } = AccountSource.Manual;

    public ICollection<Transaction> Transactions { get; set; } = [];

    public ICollection<RecurringRule> RecurringRules { get; set; } = [];

    public ICollection<Goal> Goals { get; set; } = [];

    public ICollection<Balance> Balances { get; set; } = [];

    public SimpleFinAccount? SimpleFinAccount { get; set; } = null;

    public LunchFlowAccount? LunchFlowAccount { get; set; } = null;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
