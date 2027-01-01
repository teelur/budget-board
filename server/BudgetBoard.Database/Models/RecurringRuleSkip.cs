namespace BudgetBoard.Database.Models;

/// <summary>
/// Records that the user does not expect a recurring rule's payment on one due date.
/// </summary>
public class RecurringRuleSkip
{
    public required Guid RecurringRuleID { get; set; }

    public RecurringRule? RecurringRule { get; set; }

    public required DateOnly DueDate { get; set; }
}
