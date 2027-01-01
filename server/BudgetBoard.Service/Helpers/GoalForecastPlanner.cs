using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;

namespace BudgetBoard.Service.Helpers;

/// <summary>
/// Forecasts when a goal will be reached.
/// </summary>
public static class GoalForecastPlanner
{
    /// <returns>The forecast, or null if the goal is completed or has nothing left to do.</returns>
    /// <param name="contributionOverride">
    /// A monthly contribution to try in place of the goal's own.
    /// </param>
    public static GoalForecastResponse? Plan(
        Goal goal,
        DateOnly today,
        decimal? contributionOverride = null
    )
    {
        if (goal.Completed.HasValue)
            return null;

        // A goal that started in debt, or has no amount to save, is paying off its accounts.
        return goal.InitialAmount < 0 || goal.Amount == 0
            ? PlanPayoff(goal, today, contributionOverride)
            : PlanSavings(goal, today, contributionOverride);
    }

    /// <summary>
    /// Without a strategy, several debts are treated as one at their average interest rate.
    /// </summary>
    private static GoalForecastResponse? PlanPayoff(
        Goal goal,
        DateOnly today,
        decimal? contributionOverride
    )
    {
        var accounts = new Dictionary<Guid, Account>();
        var debts = new List<DebtPayoffInput>();
        foreach (var account in goal.Accounts)
        {
            var balance = GetBalance(account, today);
            if (balance >= 0)
                continue;

            accounts.Add(account.ID, account);
            debts.Add(
                new DebtPayoffInput(
                    account.ID,
                    -balance,
                    account.InterestRate,
                    UsualPaymentEstimator.EstimateDebtPayment(account, -balance, today)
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
        var isLumpSum = goal.PayoffStrategy == null && debts.Count > 1;
        List<DebtPayoffInput> simulated = isLumpSum ? [Combine(debts)] : debts;

        var monthlyPayment =
            contributionOverride
            ?? goal.MonthlyContribution
            ?? (
                goal.CompleteDate is DateOnly completeDate
                    ? DebtPayoffCalculator.CalculateRequiredMonthlyPayment(
                        simulated,
                        GetMonthsUntil(completeDate, today),
                        strategy
                    )
                    : null
            )
            ?? 0;

        var result = DebtPayoffCalculator.Calculate(simulated, monthlyPayment, strategy);
        var other = DebtPayoffCalculator.Calculate(simulated, monthlyPayment, otherStrategy);
        var isPaidOff = result.Status == DebtPayoffStatus.PaidOff;

        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var summaries = result.Debts.ToDictionary(d => d.ID);
        var debtResponses = DebtPayoffCalculator
            .Order(debts, strategy)
            .Select(debt => new GoalPayoffDebtResponse(
                debt.ID,
                accounts[debt.ID].Name,
                debt.Balance,
                debt.AnnualInterestRate,
                debt.UsualPayment,
                summaries.TryGetValue(debt.ID, out var summary)
                    ? thisMonth.AddMonths(summary.PayoffMonth)
                    : null
            ))
            .ToList();

        List<GoalForecastBalanceResponse> balances = [];
        if (isPaidOff)
        {
            balances.Add(new GoalForecastBalanceResponse(thisMonth, debts.Sum(d => d.Balance)));
            balances.AddRange(
                result.Schedule.Select(month => new GoalForecastBalanceResponse(
                    thisMonth.AddMonths(month.Number),
                    month.Payments.Sum(p => p.Balance)
                ))
            );
        }

        return new GoalForecastResponse(
            isPaidOff ? GoalForecastStatus.Reached : GoalForecastStatus.NeverReached,
            monthlyPayment,
            debts.Any(d => d.UsualPayment != null) ? debts.Sum(d => d.UsualPayment ?? 0) : null,
            !isLumpSum && debts.Count > 1 && debts.Any(d => d.UsualPayment == null),
            isPaidOff ? thisMonth.AddMonths(result.Months) : null,
            result.Months,
            result.TotalInterest,
            isPaidOff && simulated.Count > 1 && other.Status == DebtPayoffStatus.PaidOff
                ? other.TotalInterest
                : null,
            debtResponses,
            balances
        );
    }

    private static GoalForecastResponse? PlanSavings(
        Goal goal,
        DateOnly today,
        decimal? contributionOverride
    )
    {
        var accounts = goal
            .Accounts.Select(a => (Account: a, Balance: GetBalance(a, today)))
            .ToList();
        var balance = accounts.Sum(a => a.Balance);
        var target = goal.InitialAmount + goal.Amount;
        if (balance >= target)
            return null;

        var interestBearing = accounts.Sum(a => Math.Max(a.Balance, 0));
        var interestRate =
            interestBearing > 0
                ? accounts.Sum(a => Math.Max(a.Balance, 0) * a.Account.InterestRate)
                    / interestBearing
                : 0;
        // Overdrawn accounts earn nothing, so they are set aside and interest is earned on the
        // rest in full.
        var overdrawn = interestBearing - balance;

        var monthlyContribution =
            contributionOverride
            ?? goal.MonthlyContribution
            ?? (
                goal.CompleteDate is DateOnly completeDate
                    ? SavingsForecastCalculator.CalculateRequiredMonthlyContribution(
                        interestBearing,
                        target + overdrawn,
                        interestRate,
                        GetMonthsUntil(completeDate, today)
                    )
                    : 0
            );

        var result = SavingsForecastCalculator.Calculate(
            interestBearing,
            target + overdrawn,
            interestRate,
            monthlyContribution
        );

        var estimates = accounts
            .Select(a => UsualPaymentEstimator.EstimateContribution(a.Account, a.Balance, today))
            .ToList();
        // Accounts are netted, so that moving money between them does not count as saving.
        var usual = estimates.Sum(e => e ?? 0);

        return CreateSavingsResponse(
            result,
            today,
            balance,
            overdrawn,
            monthlyContribution,
            usual > 0 ? usual : null
        );
    }

    /// <summary>
    /// Forecasts a goal that is tracked by a category. Its accounts do not count, so neither does
    /// their interest.
    /// </summary>
    /// <returns>The forecast, or null if the goal is completed or has nothing left to do.</returns>
    public static GoalForecastResponse? PlanCategorySavings(
        Goal goal,
        DateOnly today,
        decimal saved,
        decimal monthlyContribution,
        decimal? usualContribution
    )
    {
        if (goal.Completed.HasValue || saved >= goal.Amount)
            return null;

        return CreateSavingsResponse(
            SavingsForecastCalculator.Calculate(saved, goal.Amount, 0, monthlyContribution),
            today,
            saved,
            0,
            monthlyContribution,
            usualContribution > 0 ? usualContribution : null
        );
    }

    private static GoalForecastResponse CreateSavingsResponse(
        SavingsForecastResult result,
        DateOnly today,
        decimal balance,
        decimal overdrawn,
        decimal monthlyContribution,
        decimal? usualContribution
    )
    {
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        List<GoalForecastBalanceResponse> balances = [];
        if (result.Reached)
        {
            balances.Add(new GoalForecastBalanceResponse(thisMonth, balance));
            balances.AddRange(
                result.Balances.Select(
                    (b, i) =>
                        new GoalForecastBalanceResponse(thisMonth.AddMonths(i + 1), b - overdrawn)
                )
            );
        }

        return new GoalForecastResponse(
            result.Reached ? GoalForecastStatus.Reached : GoalForecastStatus.NeverReached,
            monthlyContribution,
            usualContribution,
            false,
            result.Reached ? thisMonth.AddMonths(result.Months) : null,
            result.Months,
            result.TotalInterest,
            null,
            [],
            balances
        );
    }

    private static DebtPayoffInput Combine(List<DebtPayoffInput> debts)
    {
        var balance = debts.Sum(d => d.Balance);

        return new DebtPayoffInput(
            Guid.Empty,
            balance,
            debts.Sum(d => d.Balance * d.AnnualInterestRate) / balance
        );
    }

    private static decimal GetBalance(Account account, DateOnly today) =>
        AccountBalanceHelpers.GetLatestBalanceOnOrBefore(account, today)?.Amount ?? 0;

    // A past or current target date leaves one month.
    private static int GetMonthsUntil(DateOnly date, DateOnly today) =>
        Math.Max((date.Year - today.Year) * 12 + date.Month - today.Month, 1);
}
