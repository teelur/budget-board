namespace BudgetBoard.Service.Models;

public class TransactionCreateRequest : ITransactionCreateRequest
{
    public string? SyncID { get; set; } = null;
    public decimal Amount { get; set; } = 0.0M;
    public DateOnly Date { get; set; } = DateOnly.MinValue;
    public string? Category { get; set; } = null;
    public string? Subcategory { get; set; } = null;
    public string? MerchantName { get; set; } = null;
    public string Notes { get; set; } = string.Empty;
    public IEnumerable<string>? Tags { get; set; } = [];
    public string? Source { get; set; } = null;
    public Guid AccountID { get; set; } = Guid.Empty;
}
