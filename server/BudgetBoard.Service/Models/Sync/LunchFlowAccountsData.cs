namespace BudgetBoard.Service.Models;

public class LunchFlowAccountsData : ILunchFlowAccountsData
{
    public IEnumerable<LunchFlowAccountData> Accounts { get; init; } = [];
    IEnumerable<ILunchFlowAccountData> ILunchFlowAccountsData.Accounts => Accounts;
    public int Total { get; init; }
}
