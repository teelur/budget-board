namespace BudgetBoard.Service.Models;

public class AutomaticRuleCreateRequest : IAutomaticRuleCreateRequest
{
    public ICollection<RuleParameterCreateRequest> Conditions { get; set; }
    public ICollection<RuleParameterCreateRequest> Actions { get; set; }

    public AutomaticRuleCreateRequest()
    {
        Conditions = [];
        Actions = [];
    }

    public AutomaticRuleCreateRequest(IAutomaticRuleResponse rule)
    {
        Conditions = [.. rule.Conditions.Select(c => new RuleParameterCreateRequest(c))];
        Actions = [.. rule.Actions.Select(a => new RuleParameterCreateRequest(a))];
    }
}
