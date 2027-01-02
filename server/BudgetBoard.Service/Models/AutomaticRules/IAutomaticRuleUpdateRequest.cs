namespace BudgetBoard.Service.Models;

public interface IAutomaticRuleUpdateRequest
{
    Guid ID { get; }
    ICollection<RuleParameterUpdateRequest> Conditions { get; }
    ICollection<RuleParameterUpdateRequest> Actions { get; }
}
