using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class CategoryResponse : ITransactionCategoryResponse
{
    public Guid ID { get; set; } = Guid.Empty;
    public string Value { get; set; } = string.Empty;
    public string Parent { get; set; } = string.Empty;
    public string CategoryType { get; set; } = TransactionCategoryTypes.Expense;
    public Guid UserID { get; set; } = Guid.Empty;
    public string Icon { get; set; } = string.Empty;

    public CategoryResponse(Category category)
    {
        ID = category.ID;
        Value = category.Value;
        Parent = category.Parent;
        CategoryType = category.CategoryType;
        UserID = category.UserID;
    }

    public CategoryResponse(ITransactionCategory category)
    {
        ID = Guid.Empty;
        Value = category.Value;
        Parent = category.Parent;
        CategoryType = category.CategoryType;
        UserID = Guid.Empty;
    }
}
