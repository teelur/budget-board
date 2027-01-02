namespace BudgetBoard.Service.Models;

public interface ITransactionTransferCreateRequest
{
    decimal Amount { get; }
    DateOnly Date { get; }
    Guid SourceAccountID { get; }
    Guid DestinationAccountID { get; }
    string? MerchantName { get; }
    string Notes { get; }
    IEnumerable<string>? Tags { get; }
}
