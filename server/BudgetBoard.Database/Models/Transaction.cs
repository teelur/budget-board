namespace BudgetBoard.Database.Models;

public class Transaction : ISoftDeletable
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public string? SyncID { get; set; } = null;

    public required decimal Amount { get; set; }

    public required DateOnly Date { get; set; }

    public string? Category { get; set; } = null;

    public string? Subcategory { get; set; } = null;

    public string? MerchantName { get; set; } = null;

    public DateTime? Deleted { get; set; } = null;

    public required TransactionSource Source { get; set; }

    public string Notes { get; set; } = string.Empty;

    public required Guid AccountID { get; set; }

    public Account? Account { get; set; } = null;

    public Guid? RecurringRuleID { get; set; }

    public RecurringRule? RecurringRule { get; set; }

    /// <summary>
    /// How the transaction was associated with its recurring rule. Null when there is no
    /// association, or when it predates this field.
    /// </summary>
    public RecurringLinkSource? RecurringLinkSource { get; set; }

    public ICollection<TransactionTag> TransactionTags { get; set; } = [];

    public TransactionLink? SourceTransactionLink { get; set; } = null;

    public TransactionLink? TargetTransactionLink { get; set; } = null;
}
