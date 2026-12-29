namespace BudgetBoard.Database.Models;

/// <summary>
/// Records that the user does not want a transaction associated with a recurring rule.
/// </summary>
public class RecurringRuleExclusion
{
    /// <summary>
    /// Identifier for the recurring rule.
    /// </summary>
    public required Guid RecurringRuleID { get; set; }

    /// <summary>
    /// Reference to the recurring rule.
    /// </summary>
    public RecurringRule? RecurringRule { get; set; }

    /// <summary>
    /// Identifier for the transaction that must not be associated with the rule.
    /// </summary>
    public required Guid TransactionID { get; set; }

    /// <summary>
    /// Reference to the transaction that must not be associated with the rule.
    /// </summary>
    public Transaction? Transaction { get; set; }
}
