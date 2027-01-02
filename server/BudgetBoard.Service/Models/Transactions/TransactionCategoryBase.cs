using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public class TransactionCategoryBase : ITransactionCategory
{
    public string Value { get; set; }
    public string Parent { get; set; }
    public string CategoryType { get; set; }

    [JsonConstructor]
    public TransactionCategoryBase()
    {
        Value = string.Empty;
        Parent = string.Empty;
        CategoryType = TransactionCategoryTypes.Expense;
    }
}
