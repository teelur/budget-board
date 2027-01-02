namespace BudgetBoard.Service.Models;

public interface ILunchFlowTransactionData
{
    string ID { get; }
    string AccountID { get; }
    decimal Amount { get; }
    string Currency { get; }
    string Date { get; }
    string? Merchant { get; }
    string? Description { get; }
    bool? IsPending { get; }
}
