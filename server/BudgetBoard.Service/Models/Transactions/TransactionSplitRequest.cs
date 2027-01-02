namespace BudgetBoard.Service.Models;

public class TransactionSplitRequest : ITransactionSplitRequest
{
    public Guid ID { get; set; } = Guid.Empty;
    public decimal Amount { get; set; } = 0.0M;
    public string Category { get; set; } = string.Empty;
    public string Subcategory { get; set; } = string.Empty;
}
