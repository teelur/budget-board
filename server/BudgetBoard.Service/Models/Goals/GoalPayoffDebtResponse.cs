namespace BudgetBoard.Service.Models;

/// <summary>
/// One debt in a payoff forecast.
/// </summary>
public record GoalPayoffDebtResponse(
    Guid AccountID,
    string Name,
    decimal Balance,
    decimal InterestRate,
    decimal? UsualPayment,
    DateOnly? PayoffDate
);
