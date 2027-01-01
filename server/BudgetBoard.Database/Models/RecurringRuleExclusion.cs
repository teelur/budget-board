namespace BudgetBoard.Database.Models;

/// <summary>
/// Records that the user does not want a transaction associated with a recurring rule.
/// </summary>
public class RecurringRuleExclusion
{
    public required Guid RecurringRuleID { get; set; }

    public RecurringRule? RecurringRule { get; set; }

    public required Guid TransactionID { get; set; }

    public Transaction? Transaction { get; set; }
}
