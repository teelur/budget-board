namespace BudgetBoard.Service.Models;

public interface IRuleParameterRequest
{
    string Field { get; }
    string Operator { get; }
    string Value { get; }
}
