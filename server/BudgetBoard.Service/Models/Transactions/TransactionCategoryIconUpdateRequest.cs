using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public class TransactionCategoryIconUpdateRequest : ITransactionCategoryIconUpdateRequest
{
    public string Category { get; set; }
    public string Icon { get; set; }

    [JsonConstructor]
    public TransactionCategoryIconUpdateRequest()
    {
        Category = string.Empty;
        Icon = string.Empty;
    }
}
