using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public class GoalService(
    ILogger<IGoalService> logger,
    UserDataContext userDataContext,
    INowProvider nowProvider,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer,
    INotificationDispatcher notificationDispatcher
) : IGoalService
{
    /// <inheritdoc />
    public async Task CreateGoalAsync(Guid userGuid, IGoalCreateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var today = nowProvider.Today;

        if (
            (request.MonthlyContribution == 0 || !request.MonthlyContribution.HasValue)
            && !request.CompleteDate.HasValue
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalMissingContributionOrDateLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalMissingContributionOrDateError"]
            );
        }

        if (request.MonthlyContribution.HasValue && request.CompleteDate.HasValue)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalBothDateAndContributionLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalBothDateAndContributionError"]
            );
        }

        if (request.CompleteDate.HasValue && request.CompleteDate.Value < today)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalCreatePastDateLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["GoalCreateInPastError"]);
        }

        if (!request.AccountIds.Any())
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalCreateNoAccountsLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["GoalCreateNoAccountsError"]);
        }

        decimal runningBalance = 0.0M;
        var accounts = new List<Account>();
        foreach (var accountId in request.AccountIds)
        {
            var account = userData.Accounts.FirstOrDefault((a) => a.ID == accountId);
            if (account == null)
            {
                logger.LogError("{LogMessage}", logLocalizer["GoalCreateInvalidAccountLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["GoalCreateInvalidAccountError"]
                );
            }

            runningBalance +=
                AccountBalanceHelpers.GetLatestBalanceOnOrBefore(account, today)?.Amount ?? 0;
            accounts.Add(account);
        }

        if (request.PayoffStrategy != null)
        {
            ValidatePayoffStrategy(request.PayoffStrategy, runningBalance);
        }

        var newGoal = new Goal
        {
            PayoffStrategy = request.PayoffStrategy,
            Name = request.Name,
            CompleteDate = request.CompleteDate,
            Amount = request.Amount,
            InitialAmount = request.ApplyExistingBalanceTowardsGoal ? 0.0M : runningBalance,
            MonthlyContribution = request.MonthlyContribution,
            Accounts = accounts,
            UserID = userData.Id,
        };

        userDataContext.Goals.Add(newGoal);
        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IGoalResponse>> ReadGoalsAsync(
        Guid userGuid,
        bool includeInterest
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var today = nowProvider.Today;

        var goalsResponse = new List<IGoalResponse>();
        var goals = userData.Goals.ToList();
        foreach (var goal in goals)
        {
            var payoffPlan = GoalPayoffPlanner.Plan(goal, today);
            // A chosen strategy simulates each debt, so it replaces the estimates and always
            // includes interest.
            var strategyPlan = goal.PayoffStrategy == null ? null : payoffPlan;

            goalsResponse.Add(
                new GoalResponse(goal, today)
                {
                    PayoffPlan = payoffPlan,
                    CompleteDate =
                        strategyPlan == null
                            ? EstimateGoalCompleteDate(goal, today, includeInterest)
                            : goal.CompleteDate
                                ?? strategyPlan.PayoffDate
                                ?? DateOnly.FromDateTime(DateTime.UnixEpoch),
                    // Have to manually set this, since we override the CompleteDate in the constructor.
                    IsCompleteDateEditable = goal.CompleteDate != null,
                    MonthlyContribution =
                        strategyPlan?.MonthlyPayment
                        ?? EstimateGoalMonthlyContribution(goal, today, includeInterest),
                    // Have to manually set this, since we override the MonthlyContribution in the constructor.
                    IsMonthlyContributionEditable = goal.MonthlyContribution != null,
                    MonthlyContributionProgress = GetGoalMonthlyContributionProgress(
                        goal.Accounts.SelectMany(a => a.Transactions),
                        today
                    ),
                    InterestRate = CalculateAverageInterestRate(goal, today),
                    PercentComplete = CalculatePercentComplete(goal, today),
                }
            );
        }

        return goalsResponse;
    }

    /// <inheritdoc />
    public async Task<GoalPayoffPlanResponse?> ReadPayoffPlanAsync(
        Guid userGuid,
        Guid goalID,
        decimal monthlyPayment
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, goalID);

        return GoalPayoffPlanner.Plan(goal, nowProvider.Today, Math.Max(monthlyPayment, 0));
    }

    /// <inheritdoc />
    public async Task UpdateGoalAsync(Guid userGuid, IGoalUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, request.ID);

        if (
            request.CompleteDate.IsSpecified
            && !request.CompleteDate.Value.HasValue
            && request.MonthlyContribution.IsSpecified
            && (
                !request.MonthlyContribution.Value.HasValue
                || request.MonthlyContribution.Value <= 0
            )
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalMissingContributionOrDateLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalMissingContributionOrDateError"]
            );
        }

        if (
            request.CompleteDate.IsSpecified
            && request.CompleteDate.Value.HasValue
            && request.MonthlyContribution.IsSpecified
            && request.MonthlyContribution.Value.HasValue
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalBothDateAndContributionLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalBothDateAndContributionError"]
            );
        }

        var completeDate = request.CompleteDate;
        if (
            completeDate.IsSpecified
            && completeDate.Value is DateOnly completeDateValue
            && completeDateValue < nowProvider.Today
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalUpdatePastDateLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["GoalUpdatePastDateError"]);
        }

        var monthlyContribution = request.MonthlyContribution;
        if (
            monthlyContribution.IsSpecified
            && monthlyContribution.Value is decimal monthlyContributionValue
            && monthlyContributionValue <= 0
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalUpdateNoMonthlyContributionLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalUpdateNoMonthlyContributionError"]
            );
        }

        if (request.PayoffStrategy.IsSpecified && request.PayoffStrategy.Value != null)
        {
            ValidatePayoffStrategy(request.PayoffStrategy.Value, goal.InitialAmount);
        }

        if (!string.IsNullOrEmpty(request.Name))
        {
            goal.Name = request.Name;
        }
        if (request.Amount.HasValue)
        {
            goal.Amount = request.Amount.Value;
        }
        if (request.CompleteDate.IsSpecified)
        {
            goal.CompleteDate = request.CompleteDate.Value;
        }
        if (request.MonthlyContribution.IsSpecified)
        {
            goal.MonthlyContribution = request.MonthlyContribution.Value;
        }

        if (request.PayoffStrategy.IsSpecified)
        {
            goal.PayoffStrategy = request.PayoffStrategy.Value;
        }

        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task DeleteGoalAsync(Guid userGuid, Guid guid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, guid);

        userDataContext.Goals.Remove(goal);
        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task CompleteGoalAsync(Guid userGuid, Guid goalID, DateOnly completedDate)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, goalID);

        if (goal.Completed.HasValue || !await TryCompleteGoalAsync(userGuid, goal, completedDate))
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalCompleteAlreadyCompletedLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalCompleteAlreadyCompletedError"]
            );
        }

        await NotifyGoalReachedAsync(userGuid, goal);
    }

    /// <inheritdoc />
    public async Task CompleteEligibleGoalsAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var today = nowProvider.Today;

        var goals = userData.Goals.ToList();
        foreach (var goal in goals)
        {
            // Skip goals that are already completed
            if (goal.Completed.HasValue)
                continue;

            var percentComplete = CalculatePercentComplete(goal, today);

            // Complete the goal if it's 100% complete
            if (percentComplete >= 100.0M)
            {
                var completedDate = today;
                if (await TryCompleteGoalAsync(userGuid, goal, completedDate))
                {
                    await NotifyGoalReachedAsync(userGuid, goal);
                }
            }
        }
    }

    private void ValidatePayoffStrategy(string strategy, decimal startingBalance)
    {
        if (!GoalPayoffStrategy.IsValid(strategy) || startingBalance >= 0)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalInvalidPayoffStrategyLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalInvalidPayoffStrategyError"]
            );
        }
    }

    private async Task<bool> TryCompleteGoalAsync(Guid userGuid, Goal goal, DateOnly completedDate)
    {
        if (!userDataContext.Database.IsRelational())
        {
            if (goal.Completed.HasValue)
            {
                return false;
            }

            goal.Completed = completedDate;
            await userDataContext.SaveChangesAsync();
            return true;
        }

        var updatedCount = await userDataContext
            .Goals.Where(currentGoal =>
                currentGoal.ID == goal.ID
                && currentGoal.UserID == userGuid
                && currentGoal.Completed == null
            )
            .ExecuteUpdateAsync(updates =>
                updates.SetProperty(currentGoal => currentGoal.Completed, completedDate)
            );
        if (updatedCount == 0)
        {
            return false;
        }

        goal.Completed = completedDate;
        var completedProperty = userDataContext
            .Entry(goal)
            .Property(currentGoal => currentGoal.Completed);
        completedProperty.OriginalValue = completedDate;
        completedProperty.IsModified = false;
        return true;
    }

    private async Task NotifyGoalReachedAsync(Guid userGuid, Goal goal)
    {
        try
        {
            await notificationDispatcher.DispatchAsync(
                new NotificationEvent(
                    userGuid,
                    NotificationEventTypes.GoalReached,
                    responseLocalizer["NotificationGoalReached"],
                    goal.Name
                )
            );
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["GoalNotificationDispatchFailedLog", exception.GetType().Name]
            );
        }
    }

    private async Task<ApplicationUser> GetCurrentUserAsync(Guid id)
    {
        return await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            id,
            users =>
                users
                    .Include(u => u.Goals)
                    .ThenInclude((g) => g.Accounts)
                    .ThenInclude((a) => a.Transactions)
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Balances)
        );
    }

    private Goal GetGoalById(ApplicationUser user, Guid goalId)
    {
        var goal = user.Goals.FirstOrDefault(g => g.ID == goalId);
        if (goal == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalNotFoundLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["GoalNotFoundError"]);
        }

        return goal;
    }

    private DateOnly EstimateGoalCompleteDate(
        Goal goal,
        DateOnly asOfDate,
        bool includeInterest = false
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

        decimal totalBalance = goal.Accounts.Sum(a =>
            AccountBalanceHelpers.GetLatestBalanceOnOrBefore(a, asOfDate)?.Amount ?? 0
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
            amountLeft = goal.Amount - goal.InitialAmount - totalBalance;
        }

        var numberOfMonthsLeftWithoutInterest = Math.Ceiling(
            amountLeft / (goal.MonthlyContribution ?? 0)
        );

        if (includeInterest)
        {
            var monthlyInterestRate = CalculateAverageInterestRate(goal, asOfDate) / 12;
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
                                / (
                                    ((goal.MonthlyContribution ?? 0) / monthlyInterestRate)
                                    - amountLeft
                                )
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
                                    + monthlyInterestRate * goal.Amount
                                )
                                / (
                                    (goal.MonthlyContribution ?? 0)
                                    + monthlyInterestRate * totalBalance
                                )
                            )
                        ) / Math.Log(1 + (double)monthlyInterestRate)
                    );
                }
            }

            return new DateOnly(asOfDate.Year, asOfDate.Month, 1).AddMonths(
                (int)numberOfMonthsLeftWithInterest
            );
        }

        return new DateOnly(asOfDate.Year, asOfDate.Month, 1).AddMonths(
            (int)numberOfMonthsLeftWithoutInterest
        );
    }

    private decimal EstimateGoalMonthlyContribution(
        Goal goal,
        DateOnly asOfDate,
        bool includeInterest = false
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

        decimal totalBalance = goal.Accounts.Sum(a =>
            AccountBalanceHelpers.GetLatestBalanceOnOrBefore(a, asOfDate)?.Amount ?? 0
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

        var numberOfMonthsLeft =
            (goal.CompleteDate.Value.Year - asOfDate.Year) * 12
            + (goal.CompleteDate.Value.Month - asOfDate.Month);

        if (numberOfMonthsLeft <= 0)
        {
            // The goal is already past due, so you need to contribute the rest of the goal.
            return amountLeft;
        }

        var monthlyPaymentsWithoutInterest = amountLeft / numberOfMonthsLeft;

        // For now, we will just apply this to loans.
        if (includeInterest)
        {
            var monthlyInterestRate = CalculateAverageInterestRate(goal, asOfDate) / 12;
            decimal monthlyPaymentsWithInterest = monthlyPaymentsWithoutInterest;

            if (monthlyInterestRate > 0)
            {
                if (goal.Amount == 0)
                {
                    monthlyPaymentsWithInterest =
                        amountLeft
                        * (
                            monthlyInterestRate
                            * (decimal)Math.Pow(1 + (double)monthlyInterestRate, numberOfMonthsLeft)
                            / (
                                (
                                    (decimal)
                                        Math.Pow(
                                            1 + (double)monthlyInterestRate,
                                            numberOfMonthsLeft
                                        )
                                ) - 1
                            )
                        );
                }
                else
                {
                    monthlyPaymentsWithInterest =
                        (
                            monthlyInterestRate
                            * (
                                goal.Amount
                                - totalBalance
                                    * (decimal)
                                        Math.Pow(
                                            (double)(1 + monthlyInterestRate),
                                            numberOfMonthsLeft
                                        )
                            )
                        )
                        / (
                            (decimal)Math.Pow((double)(1 + monthlyInterestRate), numberOfMonthsLeft)
                            - 1
                        );
                }
            }

            return monthlyPaymentsWithInterest;
        }

        return monthlyPaymentsWithoutInterest;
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

    private decimal CalculatePercentComplete(Goal goal, DateOnly asOfDate)
    {
        if (GoalProgressHelpers.GetEffectiveTargetAmount(goal) == 0)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalPercentCompleteZeroTargetAmountLog"]);
        }

        return GoalProgressHelpers.CalculatePercentComplete(goal, asOfDate);
    }

    private static decimal CalculateAverageInterestRate(Goal goal, DateOnly asOfDate)
    {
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
