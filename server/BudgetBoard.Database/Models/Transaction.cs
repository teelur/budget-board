namespace BudgetBoard.Database.Models;

/// <summary>
/// Describes how a transaction was associated with its recurring rule.
/// </summary>
public enum RecurringLinkSource
{
    /// <summary>
    /// The user associated the transaction.
    /// </summary>
    Manual,

    /// <summary>
    /// Every matching field agreed with the rule.
    /// </summary>
    Strict,

    /// <summary>
    /// The transaction clearly belongs to the rule, but some details differ.
    /// A better match can replace it.
    /// </summary>
    Flexible,
}

/// <summary>
/// Represents a financial transaction within an account.
/// </summary>
public class Transaction
{
    /// <summary>
    /// Unique identifier for the transaction.
    /// </summary>
    public Guid ID { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Optional external sync identifier for the transaction.
    /// </summary>
    public string? SyncID { get; set; } = null;

    /// <summary>
    /// The transaction amount.
    /// </summary>
    public required decimal Amount { get; set; }

    /// <summary>
    /// The date the transaction occurred.
    /// </summary>
    public required DateOnly Date { get; set; }

    /// <summary>
    /// The category assigned to the transaction.
    /// </summary>
    public string? Category { get; set; } = null;

    /// <summary>
    /// The subcategory assigned to the transaction.
    /// </summary>
    public string? Subcategory { get; set; } = null;

    /// <summary>
    /// The merchant name associated with the transaction.
    /// </summary>
    public string? MerchantName { get; set; } = null;

    /// <summary>
    /// The date and time when the transaction was deleted; null if active.
    /// </summary>
    public DateTime? Deleted { get; set; } = null;

    /// <summary>
    /// Source of the transaction data (e.g., manual, imported).
    /// </summary>
    public required string Source { get; set; }

    /// <summary>
    /// Additional notes or description for the transaction.
    /// </summary>
    public string Notes { get; set; } = string.Empty;

    /// <summary>
    /// Identifier for the account associated with the transaction.
    /// </summary>
    public required Guid AccountID { get; set; }

    /// <summary>
    /// Reference to the associated account.
    /// </summary>
    public Account? Account { get; set; } = null;

    /// <summary>
    /// Identifier for the recurring rule associated with the transaction, if any.
    /// </summary>
    public Guid? RecurringRuleID { get; set; }

    /// <summary>
    /// Reference to the recurring rule associated with the transaction, if any.
    /// </summary>
    public RecurringRule? RecurringRule { get; set; }

    /// <summary>
    /// How the transaction was associated with its recurring rule. Null when there is no
    /// association, or when it predates this field.
    /// </summary>
    public RecurringLinkSource? RecurringLinkSource { get; set; }

    /// <summary>
    /// Tags associated with the transaction.
    /// </summary>
    public ICollection<TransactionTag> TransactionTags { get; set; } = [];

    /// <summary>
    /// Link where this transaction is the source transaction, if any.
    /// </summary>
    public TransactionLink? SourceTransactionLink { get; set; } = null;

    /// <summary>
    /// Link where this transaction is the target transaction, if any.
    /// </summary>
    public TransactionLink? TargetTransactionLink { get; set; } = null;
}
