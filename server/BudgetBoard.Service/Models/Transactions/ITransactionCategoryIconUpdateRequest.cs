namespace BudgetBoard.Service.Models;

public interface ITransactionCategoryIconUpdateRequest
{
    public string Category { get; }
    public string Icon { get; }
}
