using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;

namespace BudgetBoard.Service.Helpers;

/// <summary>
/// Builds the payoff plan of a goal that has a payoff strategy.
/// </summary>
public static class GoalPayoffPlanner
{
    /// <returns>
    /// The plan, or null if nothing is left to pay, or there are several debts and no strategy.
    /// </returns>
    /// <param name="paymentOverride">A payment to try in place of the goal's own.</param>
    public static GoalPayoffPlanResponse? Plan(
        Goal goal,
        DateOnly today,
        decimal? paymentOverride = null
    )
    {
        // A single debt needs no strategy.
        var isSingleDebtGoal = goal.InitialAmount < 0 && goal.Accounts.Count == 1;
        if (goal.Completed.HasValue || (goal.PayoffStrategy == null && !isSingleDebtGoal))
            return null;

        var accounts = new Dictionary<Guid, Account>();
        var debts = new List<DebtPayoffInput>();
        foreach (var account in goal.Accounts)
        {
            var balance =
                AccountBalanceHelpers.GetLatestBalanceOnOrBefore(account, today)?.Amount ?? 0;
            if (balance >= 0)
                continue;

            accounts.Add(account.ID, account);
            debts.Add(
                new DebtPayoffInput(
                    account.ID,
                    -balance,
                    account.InterestRate,
                    UsualDebtPaymentEstimator.Estimate(account, -balance, today)
                )
            );
        }

        if (debts.Count == 0)
            return null;

        var strategy =
            goal.PayoffStrategy == GoalPayoffStrategy.Snowball
                ? DebtPayoffStrategy.Snowball
                : DebtPayoffStrategy.Avalanche;
        var otherStrategy =
            strategy == DebtPayoffStrategy.Snowball
                ? DebtPayoffStrategy.Avalanche
                : DebtPayoffStrategy.Snowball;

        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var monthlyPayment = paymentOverride ?? goal.MonthlyContribution ?? 0;
        if (
            paymentOverride == null
            && goal.MonthlyContribution == null
            && goal.CompleteDate is DateOnly completeDate
        )
        {
            // A past or current target date leaves one month to pay.
            var months = (completeDate.Year - today.Year) * 12 + completeDate.Month - today.Month;
            monthlyPayment =
                DebtPayoffCalculator.CalculateRequiredMonthlyPayment(
                    debts,
                    Math.Max(months, 1),
                    strategy
                ) ?? 0;
        }

        var result = DebtPayoffCalculator.Calculate(debts, monthlyPayment, strategy);
        var other = DebtPayoffCalculator.Calculate(debts, monthlyPayment, otherStrategy);
        var isPaidOff = result.Status == DebtPayoffStatus.PaidOff;

        var summaries = result.Debts.ToDictionary(d => d.ID);
        var ordered = DebtPayoffCalculator.Order(debts, strategy).Select(d => d.ID);
        var inputs = debts.ToDictionary(d => d.ID);

        var debtResponses = ordered
            .Select(id => new GoalPayoffDebtResponse(
                id,
                accounts[id].Name,
                inputs[id].Balance,
                inputs[id].AnnualInterestRate,
                inputs[id].UsualPayment,
                summaries.TryGetValue(id, out var summary)
                    ? thisMonth.AddMonths(summary.PayoffMonth)
                    : null
            ))
            .ToList();

        List<GoalPayoffBalanceResponse> balances = [];
        if (isPaidOff)
        {
            balances.Add(new GoalPayoffBalanceResponse(thisMonth, debts.Sum(d => d.Balance)));
            balances.AddRange(
                result.Schedule.Select(month => new GoalPayoffBalanceResponse(
                    thisMonth.AddMonths(month.Number),
                    month.Payments.Sum(p => p.Balance)
                ))
            );
        }

        return new GoalPayoffPlanResponse(
            isPaidOff ? GoalPayoffPlanStatus.PaidOff : GoalPayoffPlanStatus.NeverPaidOff,
            monthlyPayment,
            debts.Any(d => d.UsualPayment != null) ? debts.Sum(d => d.UsualPayment ?? 0) : null,
            debts.Count > 1 && debts.Any(d => d.UsualPayment == null),
            isPaidOff ? thisMonth.AddMonths(result.Months) : null,
            result.Months,
            result.TotalInterest,
            isPaidOff && debts.Count > 1 && other.Status == DebtPayoffStatus.PaidOff
                ? other.TotalInterest
                : null,
            debtResponses,
            balances
        );
    }
}
