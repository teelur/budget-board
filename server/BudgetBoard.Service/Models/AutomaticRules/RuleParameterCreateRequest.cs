namespace BudgetBoard.Service.Models;

public class RuleParameterCreateRequest : IRuleParameterRequest
{
    public string Field { get; set; }
    public string Operator { get; set; }
    public string Value { get; set; }

    public RuleParameterCreateRequest()
    {
        Field = string.Empty;
        Operator = string.Empty;
        Value = string.Empty;
    }

    public RuleParameterCreateRequest(IRuleParameterResponse condition)
    {
        Field = condition.Field;
        Operator = condition.Operator;
        Value = condition.Value;
    }
}
