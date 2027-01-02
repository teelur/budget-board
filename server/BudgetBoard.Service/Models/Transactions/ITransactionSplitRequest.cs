namespace BudgetBoard.Service.Models;

public interface ITransactionSplitRequest
{
    public Guid ID { get; }
    public decimal Amount { get; }
    public string Category { get; }
    public string Subcategory { get; }
}
