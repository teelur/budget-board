namespace BudgetBoard.Service.Models;

public interface ILunchFlowTransactionsData
{
    IEnumerable<ILunchFlowTransactionData> Transactions { get; }
    int Total { get; }
}
