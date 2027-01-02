namespace BudgetBoard.Service.Models;

public interface ITransactionCategoryResponse : ITransactionCategory
{
    Guid ID { get; }
    Guid UserID { get; }
    string Icon { get; }
}
