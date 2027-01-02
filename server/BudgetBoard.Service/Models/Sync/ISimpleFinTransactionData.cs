namespace BudgetBoard.Service.Models;

public interface ISimpleFinTransactionData
{
    string Id { get; }
    int Posted { get; }
    string Amount { get; }
    string Description { get; }
    int TransactedAt { get; }
    bool Pending { get; }
}
