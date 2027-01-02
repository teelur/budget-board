namespace BudgetBoard.Service.Models;

public interface IRecurringRuleUpdateRequest : IRecurringRuleRequest
{
    Guid ID { get; }
}
