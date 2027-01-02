using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public class TransactionCategoryCreateRequest : ITransactionCategoryCreateRequest
{
    public string Value { get; set; }
    public string Parent { get; set; }
    public string CategoryType { get; set; }

    [JsonConstructor]
    public TransactionCategoryCreateRequest()
    {
        Value = string.Empty;
        Parent = string.Empty;
        CategoryType = TransactionCategoryTypes.Expense;
    }
}
