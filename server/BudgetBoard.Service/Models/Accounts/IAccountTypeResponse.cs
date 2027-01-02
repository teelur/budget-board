namespace BudgetBoard.Service.Models;

public interface IAccountTypeResponse
{
    Guid ID { get; }
    string Value { get; }
    string Parent { get; }
    string Classification { get; }
}
