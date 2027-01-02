namespace BudgetBoard.Service.Models;

public class LunchFlowBalancesData : ILunchFlowBalancesData
{
    public LunchFlowBalanceData? Balance { get; init; }
    ILunchFlowBalanceData? ILunchFlowBalancesData.Balance => Balance;
}
