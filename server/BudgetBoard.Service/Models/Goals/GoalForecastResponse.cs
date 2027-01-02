namespace BudgetBoard.Service.Models;

/// <param name="UsualMonthlyContribution">What has typically been paid or saved each month.</param>
/// <param name="IsRough">True if the split between debts is not yet based on history.</param>
/// <param name="OtherStrategyTotalInterest">Interest paid if the other strategy were used.</param>
/// <param name="TotalInterest">Interest paid on debts, or earned on savings.</param>
/// <param name="Debts">Debts in the order they are targeted; empty for savings.</param>
/// <param name="Balances">Total owed or saved at the end of each month, starting with today.</param>
public record GoalForecastResponse(
    string Status,
    decimal MonthlyContribution,
    decimal? UsualMonthlyContribution,
    bool IsRough,
    DateOnly? CompletionDate,
    int Months,
    decimal TotalInterest,
    decimal? OtherStrategyTotalInterest,
    IReadOnlyList<GoalPayoffDebtResponse> Debts,
    IReadOnlyList<GoalForecastBalanceResponse> Balances
);
