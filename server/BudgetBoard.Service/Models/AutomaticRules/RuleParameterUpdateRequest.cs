namespace BudgetBoard.Service.Models;

public class RuleParameterUpdateRequest() : IRuleParameterRequest
{
    public string Field { get; set; } = string.Empty;
    public string Operator { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}
