using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public class TransactionCategoryUpdateRequest : ITransactionCategoryUpdateRequest
{
    public Guid ID { get; set; }
    public string Value { get; set; }
    public string Parent { get; set; }
    public string CategoryType { get; set; }

    [JsonConstructor]
    public TransactionCategoryUpdateRequest()
    {
        ID = Guid.Empty;
        Value = string.Empty;
        Parent = string.Empty;
        CategoryType = TransactionCategoryTypes.Expense;
    }
}
