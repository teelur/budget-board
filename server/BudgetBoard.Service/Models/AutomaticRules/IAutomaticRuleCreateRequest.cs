namespace BudgetBoard.Service.Models;

public interface IAutomaticRuleCreateRequest
{
    ICollection<RuleParameterCreateRequest> Conditions { get; }
    ICollection<RuleParameterCreateRequest> Actions { get; }
}
