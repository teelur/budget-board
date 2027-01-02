namespace BudgetBoard.Service.Models;

public interface ILunchFlowAccountsData
{
    IEnumerable<ILunchFlowAccountData> Accounts { get; }
    int Total { get; }
}
