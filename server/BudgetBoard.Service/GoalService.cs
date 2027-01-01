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

        var hasCategory = !string.IsNullOrWhiteSpace(request.CategoryName);

        // Goals with a category count what is spent in the category, so accounts are optional.
        if (!hasCategory && !request.AccountIds.Any())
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
            ValidatePayoffStrategy(request.PayoffStrategy, hasCategory ? 0 : runningBalance);
        }

        // Payoff goals track a debt balance, so they cannot use a category. The balance of the
        // accounts does not matter here, because goals with a category do not use it.
        if (hasCategory && request.Amount <= 0)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalCategoryNotSupportedLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalCategoryNotSupportedError"]
            );
        }

        // The category and the goal are saved together, so neither is left behind alone.
        await using var transaction = userDataContext.Database.IsRelational()
            ? await userDataContext.Database.BeginTransactionAsync()
            : null;

        Guid? categoryId = hasCategory
            ? await CreateGoalCategoryAsync(userData, request.CategoryName!.Trim())
            : null;

        var newGoal = new Goal
        {
            PayoffStrategy = request.PayoffStrategy,
            Name = request.Name,
            CompleteDate = request.CompleteDate,
            Amount = request.Amount,
            // Goals with a category only count what is spent in it, so there is no starting balance.
            InitialAmount =
                hasCategory || request.ApplyExistingBalanceTowardsGoal ? 0.0M : runningBalance,
            MonthlyContribution = request.MonthlyContribution,
            Accounts = accounts,
            CategoryID = categoryId,
            UserID = userData.Id,
        };

        userDataContext.Goals.Add(newGoal);
        await userDataContext.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }

        if (hasCategory)
        {
            await TryUpdateGoalBudgetAsync(userData.Id, newGoal, today);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IGoalResponse>> ReadGoalsAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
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

    /// <inheritdoc />
    public async Task UpdateGoalAsync(Guid userGuid, IGoalUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, request.ID);
        var today = nowProvider.Today;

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
            && completeDateValue < today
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

        if (goal.CategoryID.HasValue && request.Amount <= 0)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalCategoryNotSupportedLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalCategoryNotSupportedError"]
            );
        }

        List<Account>? accounts = null;
        if (request.AccountIds != null)
        {
            if (!goal.CategoryID.HasValue)
            {
                logger.LogError("{LogMessage}", logLocalizer["GoalUpdateAccountsLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["GoalUpdateAccountsError"]
                );
            }

            var accountIds = request.AccountIds.ToHashSet();
            accounts = userData.Accounts.Where(a => accountIds.Contains(a.ID)).ToList();
            if (accounts.Count != accountIds.Count)
            {
                logger.LogError("{LogMessage}", logLocalizer["GoalUpdateInvalidAccountLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["GoalCreateInvalidAccountError"]
                );
            }

            // Deleted accounts are not offered for selection, so keep them in case they are restored.
            accounts = accounts
                .Union(goal.Accounts.Where(a => a.Deleted.HasValue))
                .ToList();
        }

        // A category the user named themselves keeps its name.
        var renameCategory =
            goal.Category != null
            && !string.IsNullOrWhiteSpace(request.Name)
            && !request.Name.Equals(goal.Name, StringComparison.Ordinal)
            && IsAutomaticCategoryValue(goal.Category.Value, goal.Name);
        var oldEstimate = await EstimateGoalBudgetAsync(userData.Id, goal, today);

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
                    .Include(u => u.Goals)
                    .ThenInclude((g) => g.Category)
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Balances)
                    .Include(u => u.TransactionCategories)
                    .Include(u => u.UserSettings)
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

    /// <summary>
    /// Creates the category that tracks a goal, as a child of the "Goals" category.
    /// </summary>
    /// <returns>The ID of the new category.</returns>
    private async Task<Guid> CreateGoalCategoryAsync(ApplicationUser userData, string name)
    {
        var parent = GetGoalsParent(userData);
        var value = GetAvailableCategoryValue(
            name,
            TransactionCategoriesHelpers.GetAllTransactionCategories(userData),
            null
        );

        await transactionCategoryService.CreateTransactionCategoryAsync(
            userData.Id,
            new TransactionCategoryCreateRequest
            {
                Value = value,
                Parent = parent,
                CategoryType = TransactionCategoryTypes.Expense,
            }
        );

        return userData.TransactionCategories.Single(c => c.Value == value).ID;
    }

    /// <summary>
    /// The parent for goal categories: "Goals". Empty when a user's own "Goals" category is a
    /// subcategory, since categories only nest one level, or an income category, since its type
    /// would be inherited.
    /// </summary>
    private static string GetGoalsParent(ApplicationUser userData)
    {
        var goalsCategory = TransactionCategoriesHelpers
            .GetAllTransactionCategories(userData)
            .First(c =>
                c.Value.Equals(
                    TransactionCategoriesConstants.GoalsCategory,
                    StringComparison.OrdinalIgnoreCase
                )
            );

        return
            string.IsNullOrEmpty(goalsCategory.Parent)
            && goalsCategory.CategoryType == TransactionCategoryTypes.Expense
            ? goalsCategory.Value
            : string.Empty;
    }

    /// <summary>
    /// What a goal with a category needs this month, or 0 for a goal without one.
    /// </summary>
    private async Task<decimal> EstimateGoalBudgetAsync(Guid userId, Goal goal, DateOnly today)
    {
        if (!goal.CategoryID.HasValue)
        {
            return 0;
        }

        var progress = (await GetCategoryProgressAsync(userId, [goal], today)).GetValueOrDefault(
            goal.ID
        );
        return Math.Round(
            EstimateGoalMonthlyContribution(goal, today, progress.Total - progress.ThisMonth),
            2,
            MidpointRounding.AwayFromZero
        );
    }

    /// <summary>
    /// Updates the goal's budget after the goal is saved. The goal is kept if this fails, since a
    /// missing budget can still be added on the budgets page, and an error would invite a retry
    /// that creates the goal twice.
    /// </summary>
    /// <param name="previousEstimate">
    /// The budget is left alone if what the goal needs this month is still this amount.
    /// </param>
    private async Task TryUpdateGoalBudgetAsync(
        Guid userId,
        Goal goal,
        DateOnly today,
        decimal? previousEstimate = null
    )
    {
        try
        {
            var estimate = await EstimateGoalBudgetAsync(userId, goal, today);
            if (estimate != previousEstimate)
            {
                await UpdateGoalBudgetAsync(userId, goal, today, estimate);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["GoalBudgetUpdateFailedLog", exception.Message]
            );
        }
    }

    /// <summary>
    /// Budgets the goal's monthly contribution in the goal's category for the current month.
    /// Earlier and later months are left alone. Budgets are created and updated through the budget
    /// service, so the parent budget is raised to cover the goal.
    /// </summary>
    private async Task UpdateGoalBudgetAsync(
        Guid userId,
        Goal goal,
        DateOnly today,
        decimal limit
    )
    {
        if (goal.Category == null || limit <= 0)
        {
            return;
        }

        var month = new DateOnly(today.Year, today.Month, 1);
        var budget = (
            await userDataContext
                .Budgets.Where(b =>
                    b.UserID == userId && b.Month.Year == month.Year && b.Month.Month == month.Month
                )
                .ToListAsync()
        ).FirstOrDefault(b =>
            b.Category.Equals(goal.Category.Value, StringComparison.InvariantCultureIgnoreCase)
        );

        var isNew = budget == null;
        if (budget == null)
        {
            await budgetService.CreateBudgetsAsync(
                userId,
                [
                    new BudgetCreateRequest
                    {
                        Month = month,
                        Category = goal.Category.Value,
                        Limit = limit,
                    },
                ],
                autoManageParents: false
            );
            budget = await userDataContext.Budgets.FirstOrDefaultAsync(b =>
                b.UserID == userId
                && b.Month == month
                && b.Category == goal.Category.Value
            );
        }

        // Saving the limit through the budget service also raises the parent limit to cover its
        // children, but only when their sum goes over it (the same rule as editing a child
        // limit on the budgets page). A new budget is saved again for that reason.
        if (budget != null && (isNew || budget.Limit != limit))
        {
            await budgetService.UpdateBudgetAsync(
                userId,
                new BudgetUpdateRequest
                {
                    ID = budget.ID,
                    Limit = limit,
                    RolloverStartMonth = budget.RolloverStartMonth,
                }
            );
        }
    }

    private async Task RenameGoalCategoryAsync(ApplicationUser userData, Goal goal)
    {
        var category = goal.Category!;
        var value = GetAvailableCategoryValue(
            goal.Name.Trim(),
            TransactionCategoriesHelpers.GetAllTransactionCategories(userData),
            category.ID
        );
        if (value.Equals(category.Value, StringComparison.Ordinal))
        {
            return;
        }

        await transactionCategoryService.UpdateTransactionCategoryAsync(
            userData.Id,
            new TransactionCategoryUpdateRequest
            {
                ID = category.ID,
                Value = value,
                Parent = category.Parent,
                CategoryType = category.CategoryType,
            }
        );
    }

    /// <summary>
    /// Whether a category still has the name it was given for a goal with this name.
    /// </summary>
    private static bool IsAutomaticCategoryValue(string value, string goalName)
    {
        var name = goalName.Trim();
        var suffixedName = $"{name} Goal";
        if (
            value.Equals(name, StringComparison.OrdinalIgnoreCase)
            || value.Equals(suffixedName, StringComparison.OrdinalIgnoreCase)
        )
        {
            return true;
        }

        return value.StartsWith($"{suffixedName} ", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(value[(suffixedName.Length + 1)..], out var number)
            && number >= 2;
    }

    /// <summary>
    /// Category names must be unique, so a goal named like an existing category (for example
    /// "Travel") gets a " Goal" suffix, then a number.
    /// </summary>
    private static string GetAvailableCategoryValue(
        string name,
        IEnumerable<ITransactionCategoryResponse> allCategories,
        Guid? ownCategoryId
    )
    {
        bool IsTaken(string value) =>
            value.Equals(
                TransactionCategoriesConstants.GoalsCategory,
                StringComparison.OrdinalIgnoreCase
            )
            || allCategories.Any(c =>
                c.ID != ownCategoryId && c.Value.Equals(value, StringComparison.OrdinalIgnoreCase)
            );

        if (!IsTaken(name))
        {
            return name;
        }

        var candidate = $"{name} Goal";
        for (var suffix = 2; IsTaken(candidate); suffix++)
        {
            candidate = $"{name} Goal {suffix}";
        }

        return candidate;
    }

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
                            ((decimal)Math.Pow(1 + (double)monthlyInterestRate, numberOfMonthsLeft))
                            - 1
                        )
                    );
            }
            else
            {
                monthlyPaymentsWithInterest =
                    (
                        monthlyInterestRate
                        * (
                            goal.InitialAmount
                            + goal.Amount
                            - totalBalance
                                * (decimal)
                                    Math.Pow((double)(1 + monthlyInterestRate), numberOfMonthsLeft)
                        )
                    )
                    / (
                        (decimal)Math.Pow((double)(1 + monthlyInterestRate), numberOfMonthsLeft) - 1
                    );
            }
        }

        return monthlyPaymentsWithInterest;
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
