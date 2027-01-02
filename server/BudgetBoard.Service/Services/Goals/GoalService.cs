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

public partial class GoalService(
    ILogger<IGoalService> logger,
    UserDataContext userDataContext,
    INowProvider nowProvider,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer,
    INotificationDispatcher notificationDispatcher,
    ITransactionCategoryService transactionCategoryService,
    IBudgetService budgetService
) : IGoalService
{
    /// <inheritdoc />
    public async Task CreateGoalAsync(Guid userGuid, IGoalCreateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var today = nowProvider.Today;

        ValidateNewGoal(request, today);

        var hasCategory = !string.IsNullOrWhiteSpace(request.CategoryName);
        var accounts = GetNewGoalAccounts(userData, request.AccountIds, hasCategory);
        var runningBalance = accounts.Sum(a =>
            AccountBalanceHelpers.GetLatestBalanceOnOrBefore(a, today)?.Amount ?? 0
        );

        GoalPayoffStrategy? payoffStrategy = null;
        if (request.PayoffStrategy != null)
        {
            payoffStrategy = ParsePayoffStrategy(
                request.PayoffStrategy,
                hasCategory ? 0 : runningBalance
            );
        }

        if (hasCategory)
        {
            ValidateCategoryTarget(request.Amount);
        }

        var newGoal = new Goal
        {
            PayoffStrategy = payoffStrategy,
            Name = request.Name,
            CompleteDate = request.CompleteDate,
            Amount = request.Amount,
            // Goals with a category only count what is spent in it, so there is no starting balance.
            InitialAmount =
                hasCategory || request.ApplyExistingBalanceTowardsGoal ? 0.0M : runningBalance,
            MonthlyContribution = request.MonthlyContribution,
            Accounts = accounts,
            // Saved together with the goal, so neither is left behind alone.
            Category = hasCategory
                ? BuildGoalCategory(userData, request.CategoryName!.Trim())
                : null,
            UserID = userData.Id,
        };

        userDataContext.Goals.Add(newGoal);
        await userDataContext.SaveChangesAsync();

        if (hasCategory)
        {
            await TryUpdateGoalBudgetAsync(userData.Id, newGoal, today);
        }
    }

    private void ValidateNewGoal(IGoalCreateRequest request, DateOnly today)
    {
        if (
            (request.MonthlyContribution == 0 || !request.MonthlyContribution.HasValue)
            && !request.CompleteDate.HasValue
        )
        {
            throw Rejected(
                "GoalMissingContributionOrDateLog",
                "GoalMissingContributionOrDateError"
            );
        }

        if (request.MonthlyContribution.HasValue && request.CompleteDate.HasValue)
        {
            throw Rejected("GoalBothDateAndContributionLog", "GoalBothDateAndContributionError");
        }

        if (request.CompleteDate.HasValue && request.CompleteDate.Value < today)
        {
            throw Rejected("GoalCreatePastDateLog", "GoalCreateInPastError");
        }
    }

    private List<Account> GetNewGoalAccounts(
        ApplicationUser userData,
        IEnumerable<Guid> accountIds,
        bool hasCategory
    )
    {
        // Goals with a category count what is spent in the category, so accounts are optional.
        if (!hasCategory && !accountIds.Any())
        {
            throw Rejected("GoalCreateNoAccountsLog", "GoalCreateNoAccountsError");
        }

        return accountIds
            .Select(accountId =>
                userData.Accounts.FirstOrDefault(a => a.ID == accountId)
                ?? throw Rejected("GoalCreateInvalidAccountLog", "GoalCreateInvalidAccountError")
            )
            .ToList();
    }

    /// <summary>
    /// Payoff goals track a debt balance, so they cannot use a category. The balance of the accounts
    /// does not matter here, because goals with a category do not use it.
    /// </summary>
    private void ValidateCategoryTarget(decimal amount)
    {
        if (amount < 0)
        {
            throw Rejected("GoalCategoryTargetLog", "GoalCategoryTargetError");
        }

        if (amount == 0)
        {
            throw Rejected("GoalCategoryNotSupportedLog", "GoalCategoryNotSupportedError");
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IGoalResponse>> ReadGoalsAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid, withTransactions: true);
        var today = nowProvider.Today;

        var goalsResponse = new List<IGoalResponse>();
        var goals = userData.Goals.ToList();
        var categoryProgress = await GetCategoryProgressAsync(userData.Id, goals, today);
        foreach (var goal in goals)
        {
            var progress = categoryProgress.GetValueOrDefault(goal.ID);
            var forecast = PlanForecast(goal, today, progress);
            // A chosen strategy simulates each debt, so it replaces the estimates.
            var strategyPlan = goal.PayoffStrategy == null ? null : forecast;

            goalsResponse.Add(
                new GoalResponse(goal, today)
                {
                    Forecast = forecast,
                    CompleteDate =
                        strategyPlan == null
                            ? EstimateGoalCompleteDate(goal, today, progress.Total)
                            : goal.CompleteDate
                                ?? strategyPlan.CompletionDate
                                ?? DateOnly.FromDateTime(DateTime.UnixEpoch),
                    // Have to manually set this, since we override the CompleteDate in the constructor.
                    IsCompleteDateEditable = goal.CompleteDate != null,
                    MonthlyContribution =
                        strategyPlan?.MonthlyContribution
                        ?? EstimateGoalMonthlyContribution(
                            goal,
                            today,
                            progress.Total - progress.ThisMonth
                        ),
                    // Have to manually set this, since we override the MonthlyContribution in the constructor.
                    IsMonthlyContributionEditable = goal.MonthlyContribution != null,
                    MonthlyContributionProgress = goal.CategoryID.HasValue
                        ? progress.ThisMonth
                        : GetGoalMonthlyContributionProgress(
                            goal.Accounts.SelectMany(a => a.Transactions),
                            today
                        ),
                    InterestRate = CalculateAverageInterestRate(goal, today),
                    PercentComplete = CalculatePercentComplete(goal, today, progress.Total),
                    CurrentAmount =
                        GoalProgressHelpers.GetCurrentAmount(goal, today, progress.Total)
                        - goal.InitialAmount,
                }
            );
        }

        return goalsResponse;
    }

    /// <inheritdoc />
    public async Task UpdateGoalAsync(Guid userGuid, IGoalUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, request.ID);
        var today = nowProvider.Today;

        ValidateGoalUpdate(request, today);

        GoalPayoffStrategy? payoffStrategy = null;
        if (request.PayoffStrategy.IsSpecified && request.PayoffStrategy.Value != null)
        {
            payoffStrategy = ParsePayoffStrategy(request.PayoffStrategy.Value, goal.InitialAmount);
        }

        if (goal.CategoryID.HasValue && request.Amount <= 0)
        {
            throw Rejected("GoalCategoryTargetLog", "GoalCategoryTargetError");
        }

        var accounts =
            request.AccountIds == null
                ? null
                : GetUpdatedGoalAccounts(userData, goal, request.AccountIds);

        // A category the user named themselves keeps its name.
        var renameCategory =
            goal.Category != null
            && !string.IsNullOrWhiteSpace(request.Name)
            && !request.Name.Equals(goal.Name, StringComparison.Ordinal)
            && IsAutomaticCategoryValue(goal.Category.Value, goal.Name);
        var oldEstimate = await EstimateGoalBudgetAsync(userData.Id, goal, today);

        ApplyGoalUpdate(goal, request, payoffStrategy);
        if (accounts != null)
        {
            goal.Accounts = accounts;
        }

        if (renameCategory)
        {
            // Renaming the category also updates its transactions, budgets and rules. It saves the
            // goal changes with it, so neither is kept if the rename fails.
            await RenameGoalCategoryAsync(userData, goal);
        }

        await userDataContext.SaveChangesAsync();

        // An edit that does not change what this month needs leaves a budget the user has edited
        // alone.
        await TryUpdateGoalBudgetAsync(userData.Id, goal, today, oldEstimate);
    }

    private void ValidateGoalUpdate(IGoalUpdateRequest request, DateOnly today)
    {
        var completeDate = request.CompleteDate;
        var monthlyContribution = request.MonthlyContribution;

        if (
            completeDate.IsSpecified
            && !completeDate.Value.HasValue
            && monthlyContribution.IsSpecified
            && (!monthlyContribution.Value.HasValue || monthlyContribution.Value <= 0)
        )
        {
            throw Rejected(
                "GoalMissingContributionOrDateLog",
                "GoalMissingContributionOrDateError"
            );
        }

        if (
            completeDate.IsSpecified
            && completeDate.Value.HasValue
            && monthlyContribution.IsSpecified
            && monthlyContribution.Value.HasValue
        )
        {
            throw Rejected("GoalBothDateAndContributionLog", "GoalBothDateAndContributionError");
        }

        if (completeDate.IsSpecified && completeDate.Value < today)
        {
            throw Rejected("GoalUpdatePastDateLog", "GoalUpdatePastDateError");
        }

        if (monthlyContribution.IsSpecified && monthlyContribution.Value <= 0)
        {
            throw Rejected(
                "GoalUpdateNoMonthlyContributionLog",
                "GoalUpdateNoMonthlyContributionError"
            );
        }
    }

    private List<Account> GetUpdatedGoalAccounts(
        ApplicationUser userData,
        Goal goal,
        IEnumerable<Guid> requestedAccountIds
    )
    {
        if (!goal.CategoryID.HasValue)
        {
            throw Rejected("GoalUpdateAccountsLog", "GoalUpdateAccountsError");
        }

        var accountIds = requestedAccountIds.ToHashSet();
        var accounts = userData.Accounts.Where(a => accountIds.Contains(a.ID)).ToList();
        if (accounts.Count != accountIds.Count)
        {
            throw Rejected("GoalUpdateInvalidAccountLog", "GoalCreateInvalidAccountError");
        }

        // Deleted accounts are not offered for selection, so keep them in case they are restored.
        return accounts.Union(goal.Accounts.Where(a => a.IsDeleted())).ToList();
    }

    private static void ApplyGoalUpdate(
        Goal goal,
        IGoalUpdateRequest request,
        GoalPayoffStrategy? payoffStrategy
    )
    {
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
            goal.PayoffStrategy = payoffStrategy;
        }
    }

    /// <inheritdoc />
    public async Task DeleteGoalAsync(Guid userGuid, Guid guid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, guid);

        if (goal.Category != null && string.IsNullOrEmpty(goal.Category.Parent))
        {
            // The category was moved to the top level, but its history still belongs in "Goals".
            goal.Category.Parent = GetGoalsParent(userData);
        }

        userDataContext.Goals.Remove(goal);

        if (goal.CategoryID is Guid categoryId)
        {
            // The goal's category goes too. Its transactions move to the parent category so the
            // history is kept. This saves the goal removal with it.
            await transactionCategoryService.DeleteTransactionCategoryIntoParentAsync(
                userGuid,
                categoryId
            );
            return;
        }

        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task CompleteGoalAsync(Guid userGuid, Guid goalID, DateOnly completedDate)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, goalID);

        if (goal.Completed.HasValue || !await TryCompleteGoalAsync(userGuid, goal, completedDate))
        {
            throw Rejected("GoalCompleteAlreadyCompletedLog", "GoalCompleteAlreadyCompletedError");
        }

        await NotifyGoalReachedAsync(userGuid, goal);
    }

    /// <inheritdoc />
    public async Task CompleteEligibleGoalsAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var today = nowProvider.Today;

        var goals = userData.Goals.ToList();
        var categoryProgress = await GetCategoryProgressAsync(userData.Id, goals, today);
        foreach (var goal in goals)
        {
            // Skip goals that are already completed
            if (goal.Completed.HasValue)
                continue;

            var percentComplete = CalculatePercentComplete(
                goal,
                today,
                categoryProgress.GetValueOrDefault(goal.ID).Total
            );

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

    private GoalPayoffStrategy ParsePayoffStrategy(string text, decimal startingBalance)
    {
        if (!EnumText<GoalPayoffStrategy>.TryParse(text, out var strategy) || startingBalance >= 0)
        {
            throw Rejected("GoalInvalidPayoffStrategyLog", "GoalInvalidPayoffStrategyError");
        }

        return strategy;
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

    private BudgetBoardServiceException Rejected(string logKey, string errorKey)
    {
        logger.LogError("{LogMessage}", logLocalizer[logKey]);
        return new BudgetBoardServiceException(responseLocalizer[errorKey]);
    }

    private async Task<ApplicationUser> GetCurrentUserAsync(Guid id, bool withTransactions = false)
    {
        return await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            id,
            users =>
            {
                var query = users
                    .Include(u => u.Goals)
                    .ThenInclude((g) => g.Accounts)
                    .Include(u => u.Goals)
                    .ThenInclude((g) => g.Category)
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Balances)
                    .Include(u => u.TransactionCategories)
                    .Include(u => u.UserSettings);

                return withTransactions
                    ? query
                        .Include(u => u.Goals)
                        .ThenInclude(g => g.Accounts)
                        .ThenInclude(a => a.Transactions)
                    : query;
            }
        );
    }

    private Goal GetGoalById(ApplicationUser user, Guid goalId)
    {
        var goal = user.Goals.FirstOrDefault(g => g.ID == goalId);
        if (goal == null)
        {
            throw Rejected("GoalNotFoundLog", "GoalNotFoundError");
        }

        return goal;
    }
}
