namespace BudgetBoard.Service.Models;

public interface IAccountTypeUpdateRequest
{
    Guid ID { get; }
    string? Value { get; }
    string? Parent { get; }
    string? Classification { get; }
}
