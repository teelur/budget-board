namespace BudgetBoard.Service.Models;

public class TransactionTransferCreateRequest : ITransactionTransferCreateRequest
{
    public decimal Amount { get; set; } = 0.0M;
    public DateOnly Date { get; set; } = DateOnly.MinValue;
    public Guid SourceAccountID { get; set; } = Guid.Empty;
    public Guid DestinationAccountID { get; set; } = Guid.Empty;
    public string? MerchantName { get; set; } = null;
    public string Notes { get; set; } = string.Empty;
    public IEnumerable<string>? Tags { get; set; } = [];
}
