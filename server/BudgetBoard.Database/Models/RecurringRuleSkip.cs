namespace BudgetBoard.Database.Models;

/// <summary>
/// Records that the user does not expect a recurring rule's payment on one due date.
/// </summary>
public class RecurringRuleSkip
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
    /// Due date of the payment that will not happen.
    /// </summary>
    public required DateOnly DueDate { get; set; }
}
