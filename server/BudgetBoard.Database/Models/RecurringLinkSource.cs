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
