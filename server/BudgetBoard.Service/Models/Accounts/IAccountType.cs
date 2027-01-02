namespace BudgetBoard.Service.Models;

public interface IAccountType
{
    public string Value { get; }
    public string Parent { get; }
    public string Classification { get; }
}
