namespace BudgetBoard.Service.Models;

public interface ITransactionCategoryUpdateRequest : ITransactionCategory
{
    Guid ID { get; }
}
