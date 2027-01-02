using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public partial class GoalService
{
    /// <inheritdoc />
    public async Task<GoalForecastResponse?> ReadForecastAsync(
        Guid userGuid,
        Guid goalID,
        decimal monthlyContribution
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, goalID);
        var today = nowProvider.Today;
        var categoryProgress = await GetCategoryProgressAsync(userData.Id, [goal], today);

        return PlanForecast(
            goal,
            today,
            categoryProgress.GetValueOrDefault(goal.ID),
            Math.Max(monthlyContribution, 0)
        );
    }

    /// <summary>
    /// Forecasts a goal. A goal with a category is forecast from what its category has collected,
    /// with the monthly amount that is budgeted for it.
    /// </summary>
    private GoalForecastResponse? PlanForecast(
        Goal goal,
        DateOnly today,
        CategoryProgress progress,
        decimal? contributionOverride = null
    ) =>
        goal.CategoryID.HasValue
            ? GoalForecastPlanner.PlanCategorySavings(
                goal,
                today,
                progress.Total,
                contributionOverride
                    ?? EstimateGoalMonthlyContribution(
                        goal,
                        today,
                        progress.Total - progress.ThisMonth
                    ),
                progress.UsualMonthly
            )
            : GoalForecastPlanner.Plan(goal, today, contributionOverride);

    /// <param name="UsualMonthly">
    /// The average of the last three complete months, or null if there is no history.
    /// </param>
    private readonly record struct CategoryProgress(
        decimal Total,
        decimal ThisMonth,
        decimal? UsualMonthly
    );

    /// <summary>
    /// For goals with a category, what has been put towards the goal in total, in the current month
    /// and in a usual month. Outside the goal's own accounts, spending is stored as negative
    /// amounts, so it is flipped to count as progress, and money coming back reduces it. Inside the
    /// goal's own accounts, money in raises progress and money out lowers it.
    /// A linked transfer counts once: by the side outside the goal's accounts, or by the side
    /// inside them when only that one is in the category.
    /// </summary>
    private async Task<Dictionary<Guid, CategoryProgress>> GetCategoryProgressAsync(
        Guid userId,
        IEnumerable<Goal> goals,
        DateOnly asOfDate
    )
    {
        var categoryGoals = goals.Where(g => g.Category != null).ToList();
        if (categoryGoals.Count == 0)
        {
            return [];
        }

        var categoryValues = categoryGoals.Select(g => g.Category!.Value.ToLower()).ToList();
        var transactions = await CategorySpendHelpers
            .QueryBudgetedTransactions(userDataContext, userId)
            .Where(t =>
                t.Date <= asOfDate
                && (
                    categoryValues.Contains(t.Category!.ToLower())
                    || categoryValues.Contains(t.Subcategory!.ToLower())
                )
            )
            .Select(t => new
            {
                t.ID,
                t.Category,
                t.Subcategory,
                t.Date,
                t.Amount,
                t.AccountID,
                LinkedID = (Guid?)t.SourceTransactionLink!.TargetTransactionID
                    ?? (Guid?)t.TargetTransactionLink!.SourceTransactionID,
                LinkedAccountID = (Guid?)t.SourceTransactionLink!.TargetTransaction!.AccountID
                    ?? (Guid?)t.TargetTransactionLink!.SourceTransaction!.AccountID,
            })
            .ToListAsync();

        return categoryGoals.ToDictionary(
            g => g.ID,
            g =>
            {
                var goalAccountIds = g.Accounts.Select(a => a.ID).ToHashSet();
                var matching = transactions
                    .Where(t =>
                        CategorySpendHelpers.CountsTowardCategory(
                            t.Category,
                            t.Subcategory,
                            g.Category!.Value
                        )
                    )
                    .ToList();
                var matchingIds = matching.Select(t => t.ID).ToHashSet();

                var contributions = matching
                    .Select(t =>
                    {
                        if (!goalAccountIds.Contains(t.AccountID))
                        {
                            return (t.Date, Amount: -t.Amount);
                        }

                        // The other side counts already, or the money stayed within the goal.
                        var isCovered =
                            t.LinkedID != null
                            && (
                                matchingIds.Contains(t.LinkedID.Value)
                                || goalAccountIds.Contains(t.LinkedAccountID!.Value)
                            );
                        return (t.Date, Amount: isCovered ? 0 : t.Amount);
                    })
                    .ToList();

                return new CategoryProgress(
                    contributions.Sum(c => c.Amount),
                    contributions
                        .Where(c => c.Date.Year == asOfDate.Year && c.Date.Month == asOfDate.Month)
                        .Sum(c => c.Amount),
                    UsualPaymentEstimator.AverageRecentMonths(contributions, asOfDate)
                );
            }
        );
    }

    private DateOnly EstimateGoalCompleteDate(
        Goal goal,
        DateOnly asOfDate,
        decimal categoryContributions
    )
    {
        if (goal.CompleteDate.HasValue)
        {
            return goal.CompleteDate.Value;
        }

        // If a complete date has not been set, then a monthly contribution is required.
        if (goal.MonthlyContribution == null || goal.MonthlyContribution == 0)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalEstimateNoMonthlyContributionLog"]);
            return DateOnly.FromDateTime(DateTime.UnixEpoch);
        }

        decimal totalBalance = GoalProgressHelpers.GetCurrentAmount(
            goal,
            asOfDate,
            categoryContributions
        );
        decimal amountLeft;
        if (goal.InitialAmount < 0)
        {
            // The amount for a debt is just the value of the debt.
            amountLeft = Math.Abs(totalBalance);
        }
        else
        {
            // The initial amount is the account balance at the time the goal was created.
            // If a user wishes to include the starting balance in the goal,
            // the initial amount will be set to zero.
            amountLeft = goal.InitialAmount + goal.Amount - totalBalance;
        }

        var numberOfMonthsLeftWithoutInterest = Math.Ceiling(
            amountLeft / (goal.MonthlyContribution ?? 0)
        );

        var monthlyInterestRate = CalculateAverageInterestRate(goal, asOfDate) / 12;
        // A payment that never outpaces the interest on a debt leaves no completion date.
        if (
            goal.Amount == 0
            && monthlyInterestRate > 0
            && goal.MonthlyContribution <= monthlyInterestRate * amountLeft
        )
        {
            return DateOnly.FromDateTime(DateTime.UnixEpoch);
        }

        double numberOfMonthsLeftWithInterest = (double)numberOfMonthsLeftWithoutInterest;
        if (monthlyInterestRate > 0)
        {
            if (goal.Amount == 0)
            {
                numberOfMonthsLeftWithInterest = Math.Ceiling(
                    Math.Log(
                        (double)(
                            (goal.MonthlyContribution ?? 0)
                            / monthlyInterestRate
                            / (((goal.MonthlyContribution ?? 0) / monthlyInterestRate) - amountLeft)
                        )
                    ) / Math.Log(1 + (double)monthlyInterestRate)
                );
            }
            else
            {
                numberOfMonthsLeftWithInterest = Math.Ceiling(
                    Math.Log(
                        (double)(
                            (
                                (goal.MonthlyContribution ?? 0)
                                + monthlyInterestRate * (goal.InitialAmount + goal.Amount)
                            )
                            / ((goal.MonthlyContribution ?? 0) + monthlyInterestRate * totalBalance)
                        )
                    ) / Math.Log(1 + (double)monthlyInterestRate)
                );
            }
        }

        return new DateOnly(asOfDate.Year, asOfDate.Month, 1).AddMonths(
            (int)numberOfMonthsLeftWithInterest
        );
    }

    /// <summary>
    /// What a goal needs each month to be reached in time. For goals with a category, this is worked
    /// out from the contributions before the current month. The result then covers the whole month,
    /// so it can be compared with everything put in this month.
    /// </summary>
    private decimal EstimateGoalMonthlyContribution(
        Goal goal,
        DateOnly asOfDate,
        decimal categoryContributionsBeforeThisMonth
    )
    {
        if (goal.MonthlyContribution.HasValue)
        {
            return goal.MonthlyContribution.Value;
        }

        // If a monthly contribution has not been set, then a complete date is required.
        if (!goal.CompleteDate.HasValue)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalEstimateNoCompleteDateLog"]);
            return 0;
        }

        decimal totalBalance = GoalProgressHelpers.GetCurrentAmount(
            goal,
            asOfDate,
            categoryContributionsBeforeThisMonth
        );
        decimal amountLeft;
        if (goal.Amount == 0)
        {
            // The amount for a debt is just the value of the debt.
            amountLeft = Math.Abs(totalBalance);
        }
        else
        {
            // The initial amount is the account balance at the time the goal was created.
            // If a user wishes to include the starting balance in the goal,
            // the initial amount will be set to zero.
            amountLeft = goal.Amount - (totalBalance - goal.InitialAmount);
        }

        if (goal.CategoryID.HasValue && amountLeft < 0)
        {
            // The goal was reached before this month.
            return 0;
        }

        var numberOfMonthsLeft =
            (goal.CompleteDate.Value.Year - asOfDate.Year) * 12
            + (goal.CompleteDate.Value.Month - asOfDate.Month);

        if (numberOfMonthsLeft <= 0)
        {
            // The goal is already past due, so you need to contribute the rest of the goal.
            return amountLeft;
        }

        var monthlyPaymentsWithoutInterest = amountLeft / numberOfMonthsLeft;

        if (goal.CategoryID.HasValue)
        {
            // Rounded up to the cent, so that paying it every month reaches the goal in time.
            return Math.Round(
                monthlyPaymentsWithoutInterest,
                2,
                MidpointRounding.ToPositiveInfinity
            );
        }

        var monthlyInterestRate = CalculateAverageInterestRate(goal, asOfDate) / 12;
        if (monthlyInterestRate <= 0)
        {
            return monthlyPaymentsWithoutInterest;
        }

        return goal.Amount == 0
            ? CalculateDebtPayment(amountLeft, monthlyInterestRate, numberOfMonthsLeft)
            : CalculateSavingsContribution(
                goal,
                totalBalance,
                monthlyInterestRate,
                numberOfMonthsLeft
            );
    }

    /// <summary>
    /// The level monthly payment that clears a debt in the given number of months.
    /// </summary>
    private static decimal CalculateDebtPayment(
        decimal amountLeft,
        decimal monthlyInterestRate,
        int numberOfMonths
    )
    {
        var growth = (decimal)Math.Pow(1 + (double)monthlyInterestRate, numberOfMonths);
        return amountLeft * (monthlyInterestRate * growth / (growth - 1));
    }

    /// <summary>
    /// The level monthly contribution that reaches a savings target while the balance earns interest.
    /// </summary>
    private static decimal CalculateSavingsContribution(
        Goal goal,
        decimal totalBalance,
        decimal monthlyInterestRate,
        int numberOfMonths
    )
    {
        var growth = (decimal)Math.Pow((double)(1 + monthlyInterestRate), numberOfMonths);
        return monthlyInterestRate
            * (goal.InitialAmount + goal.Amount - totalBalance * growth)
            / (growth - 1);
    }

    private static decimal GetGoalMonthlyContributionProgress(
        IEnumerable<Transaction> transactions,
        DateOnly asOfDate
    )
    {
        if (!transactions.Any())
        {
            return 0;
        }

        return transactions
            .Where(t =>
                t.Date <= asOfDate && t.Date.Year == asOfDate.Year && t.Date.Month == asOfDate.Month
            )
            .Sum(t => t.Amount);
    }

    private decimal CalculatePercentComplete(
        Goal goal,
        DateOnly asOfDate,
        decimal categoryContributions
    )
    {
        if (GoalProgressHelpers.GetEffectiveTargetAmount(goal) == 0)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalPercentCompleteZeroTargetAmountLog"]);
        }

        return GoalProgressHelpers.CalculatePercentComplete(goal, asOfDate, categoryContributions);
    }

    private static decimal CalculateAverageInterestRate(Goal goal, DateOnly asOfDate)
    {
        // Goals with a category do not use the account balances, so interest does not apply.
        if (goal.CategoryID.HasValue)
            return 0;

        var weightedInterestRates = new List<decimal>();
        var totalBalance = 0.0M;

        foreach (var account in goal.Accounts)
        {
            var balance = AccountBalanceHelpers.GetLatestBalanceOnOrBefore(account, asOfDate);

            if (balance == null || balance.Amount == 0)
                continue;

            var interestRate = account.InterestRate;
            var weightedInterestRate = interestRate * balance.Amount;

            if (weightedInterestRate == 0)
                continue;

            weightedInterestRates.Add(weightedInterestRate);
            totalBalance += balance.Amount;
        }

        return weightedInterestRates.Count > 0 ? weightedInterestRates.Sum() / totalBalance : 0;
    }
}
