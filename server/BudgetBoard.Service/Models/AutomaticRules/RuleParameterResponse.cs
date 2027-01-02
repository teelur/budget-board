using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class RuleParameterResponse : IRuleParameterResponse
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public string Field { get; set; } = string.Empty;
    public string Operator { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;

    public RuleParameterResponse(RuleCondition condition)
    {
        ID = condition.ID;
        Field = condition.Field;
        Operator = condition.Operator;
        Value = condition.Value;
    }

    public RuleParameterResponse(RuleAction action)
    {
        ID = action.ID;
        Field = action.Field;
        Operator = action.Operator;
        Value = action.Value;
    }
}
