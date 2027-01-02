namespace BudgetBoard.Service.Models;

public class LunchFlowBalanceData : ILunchFlowBalanceData
{
    public decimal Amount { get; init; } = 0;
    public string Currency { get; init; } = string.Empty;
}
