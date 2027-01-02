using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class AutomaticRuleResponse : IAutomaticRuleResponse
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public ICollection<RuleParameterResponse> Conditions { get; set; } = [];
    public ICollection<RuleParameterResponse> Actions { get; set; } = [];

    public AutomaticRuleResponse(AutomaticRule rule)
    {
        ID = rule.ID;
        Conditions = [.. rule.Conditions.Select(c => new RuleParameterResponse(c))];
        Actions = [.. rule.Actions.Select(a => new RuleParameterResponse(a))];
    }
}
