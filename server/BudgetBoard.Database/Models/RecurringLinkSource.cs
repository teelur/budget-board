namespace BudgetBoard.Database.Models;

public enum RecurringLinkSource
{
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
