using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Helpers;

public static class GoalProgressHelpers
{
    public static decimal GetEffectiveTargetAmount(Goal goal) =>
        goal.InitialAmount < 0 ? Math.Abs(goal.InitialAmount) : goal.Amount;

    /// <summary>
    /// The amount currently counted towards a goal, before the initial amount is taken off.
    /// Goals with a category use what has been spent in that category; other goals use the
    /// balance of their accounts.
    /// </summary>
    public static decimal GetCurrentAmount(
        Goal goal,
        DateOnly asOfDate,
        decimal categoryContributions = 0
    ) =>
        goal.CategoryID.HasValue
            ? categoryContributions
            : goal.Accounts.Sum(account =>
                AccountBalanceHelpers.GetLatestBalanceOnOrBefore(account, asOfDate)?.Amount ?? 0
            );

    public static decimal CalculatePercentComplete(
        Goal goal,
        DateOnly asOfDate,
        decimal categoryContributions = 0
    )
    {
        var targetAmount = GetEffectiveTargetAmount(goal);
        if (targetAmount == 0)
        {
            return 0;
        }

        var currentProgress =
            GetCurrentAmount(goal, asOfDate, categoryContributions) - goal.InitialAmount;
        var percentComplete = currentProgress / targetAmount * 100;

        return percentComplete > 100 ? 100 : percentComplete;
    }
}
