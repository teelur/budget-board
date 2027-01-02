namespace BudgetBoard.Service.Models;

public interface ITransactionCategory
{
    public string Value { get; }
    public string Parent { get; }
    public string CategoryType { get; }
}
