namespace BudgetBoard.Service.Models;

public class LunchFlowTransactionsData : ILunchFlowTransactionsData
{
    public IEnumerable<LunchFlowTransactionData> Transactions { get; init; } = [];
    IEnumerable<ILunchFlowTransactionData> ILunchFlowTransactionsData.Transactions => Transactions;
    public int Total { get; init; }
}
