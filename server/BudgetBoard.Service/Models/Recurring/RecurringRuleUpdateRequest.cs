namespace BudgetBoard.Service.Models;

public class RecurringRuleUpdateRequest : RecurringRuleCreateRequest, IRecurringRuleUpdateRequest
{
    public Guid ID { get; set; }
}
