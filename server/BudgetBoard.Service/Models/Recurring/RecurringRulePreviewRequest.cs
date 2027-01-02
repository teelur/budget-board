namespace BudgetBoard.Service.Models;

public class RecurringRulePreviewRequest : RecurringRuleCreateRequest
{
    /// <summary>
    /// The rule being edited, or null for a new rule.
    /// </summary>
    public Guid? ID { get; set; }
}
