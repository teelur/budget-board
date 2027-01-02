namespace BudgetBoard.Service.Models;

public interface ITransactionCreateRequest
{
    string? SyncID { get; }
    decimal Amount { get; }
    DateOnly Date { get; }
    string? Category { get; }
    string? Subcategory { get; }
    string? MerchantName { get; }
    string Notes { get; }
    IEnumerable<string>? Tags { get; }
    string? Source { get; }
    Guid AccountID { get; }
}
