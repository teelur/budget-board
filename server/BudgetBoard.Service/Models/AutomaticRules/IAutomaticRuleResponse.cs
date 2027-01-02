namespace BudgetBoard.Service.Models;

public interface IAutomaticRuleResponse
{
    Guid ID { get; }
    ICollection<RuleParameterResponse> Conditions { get; }
    ICollection<RuleParameterResponse> Actions { get; }
}
