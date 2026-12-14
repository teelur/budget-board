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
    private const string GoalsParentCategory = "Goals";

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

        var hasCategory =
            request.CategoryID.HasValue || !string.IsNullOrWhiteSpace(request.CategoryName);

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

        // Payoff goals track a debt balance, so they cannot use a category.
        var isPayoffGoal =
            request.Amount == 0 || (!request.ApplyExistingBalanceTowardsGoal && runningBalance < 0);
        if (hasCategory && isPayoffGoal)
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalCategoryNotSupportedLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["GoalCategoryNotSupportedError"]
            );
        }

        var existingCategory = request.CategoryID.HasValue
            ? GetLinkableCategory(userData, request.CategoryID.Value)
            : null;

        var newGoal = new Goal
        {
            Name = request.Name,
            CompleteDate = request.CompleteDate,
            Amount = request.Amount,
            // Goals with a category only count what is spent in it, so there is no starting balance.
            InitialAmount =
                hasCategory || request.ApplyExistingBalanceTowardsGoal ? 0.0M : runningBalance,
            MonthlyContribution = request.MonthlyContribution,
            Accounts = accounts,
            CategoryID = existingCategory?.ID,
            UserID = userData.Id,
        };

        userDataContext.Goals.Add(newGoal);

        if (hasCategory && existingCategory == null)
        {
            // Creating the category saves the goal with it, so neither is kept if validation fails.
            newGoal.CategoryID = await CreateGoalCategoryAsync(
                userData,
                request.CategoryName!.Trim()
            );
        }

        await userDataContext.SaveChangesAsync();

        await UpdateGoalBudgetAsync(userData.Id, newGoal);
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
        var categoryProgress = await GetCategoryProgressAsync(userData.Id, goals, today);
        foreach (var goal in goals)
        {
            var progress = categoryProgress.GetValueOrDefault(goal.ID);
            goalsResponse.Add(
                new GoalResponse(goal, today)
                {
                    CompleteDate = EstimateGoalCompleteDate(
                        goal,
                        today,
                        progress.Total,
                        includeInterest
                    ),
                    // Have to manually set this, since we override the CompleteDate in the constructor.
                    IsCompleteDateEditable = goal.CompleteDate != null,
                    MonthlyContribution = EstimateGoalMonthlyContribution(
                        goal,
                        today,
                        progress.Total,
                        includeInterest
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

        var renameCategory =
            goal.Category != null
            && !string.IsNullOrEmpty(request.Name)
            && !request.Name.Equals(goal.Name, StringComparison.Ordinal);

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

        if (renameCategory)
        {
            // Renaming the category also updates its transactions, budgets and rules. It saves the
            // goal changes with it, so neither is kept if the rename fails.
            await RenameGoalCategoryAsync(userData, goal);
        }

        await userDataContext.SaveChangesAsync();

        if (
            request.MonthlyContribution.IsSpecified
            || request.CompleteDate.IsSpecified
            || request.Amount.HasValue
        )
        {
            await UpdateGoalBudgetAsync(userData.Id, goal);
        }
    }

    /// <inheritdoc />
    public async Task DeleteGoalAsync(Guid userGuid, Guid guid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var goal = GetGoalById(userData, guid);

        userDataContext.Goals.Remove(goal);

        if (goal.CategoryID is Guid categoryId)
        {
            if (goal.Category != null)
            {
                await LowerParentBudgetsAsync(userData.Id, goal.Category);
            }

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

        if (
            goal.Completed.HasValue
            || !await TryCompleteGoalAsync(userGuid, goal, completedDate)
        )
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

    private async Task<bool> TryCompleteGoalAsync(
        Guid userGuid,
        Goal goal,
        DateOnly completedDate
    )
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

        var updatedCount = await userDataContext.Goals
            .Where(currentGoal =>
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
        var completedProperty = userDataContext.Entry(goal).Property(currentGoal => currentGoal.Completed);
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
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);

        var goalsCategory = allCategories.FirstOrDefault(c =>
            c.Value.Equals(GoalsParentCategory, StringComparison.OrdinalIgnoreCase)
        );
        if (goalsCategory == null)
        {
            // Built-in categories are disabled, so add a custom "Goals" parent.
            await transactionCategoryService.CreateTransactionCategoryAsync(
                userData.Id,
                new TransactionCategoryCreateRequest
                {
                    Value = GoalsParentCategory,
                    Parent = string.Empty,
                    CategoryType = TransactionCategoryTypes.Expense,
                }
            );
            allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        }

        var parent =
            goalsCategory == null || string.IsNullOrEmpty(goalsCategory.Parent)
                ? goalsCategory?.Value ?? GoalsParentCategory
                : string.Empty;
        var value = GetAvailableCategoryValue(name, allCategories, null);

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
    /// Budgets the goal's monthly contribution in the goal's category for the current month.
    /// Earlier and later months are left alone. Budgets are created and updated through the budget
    /// service, so the parent budget is raised to cover the goal.
    /// </summary>
    private async Task UpdateGoalBudgetAsync(Guid userId, Goal goal)
    {
        if (goal.CategoryID is not Guid categoryId)
        {
            return;
        }

        goal.Category ??= await userDataContext.TransactionCategories.FindAsync(categoryId);
        if (goal.Category == null)
        {
            return;
        }

        var today = nowProvider.Today;
        var progress = await GetCategoryProgressAsync(userId, [goal], today);
        var limit = Math.Round(
            EstimateGoalMonthlyContribution(goal, today, progress.GetValueOrDefault(goal.ID).Total),
            2,
            MidpointRounding.AwayFromZero
        );
        if (limit <= 0)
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

        try
        {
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
                    autoManageParents: true
                );
            }
            else if (budget.Limit != limit)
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
        catch (BudgetBoardServiceException exception)
        {
            // The goal is saved already; a missing budget can still be added on the budgets page.
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["GoalBudgetUpdateFailedLog", exception.Message]
            );
        }
    }

    /// <summary>
    /// Takes the goal's budgets off its parent's budgets before the goal's category is deleted,
    /// so the parent does not keep budgeting for a goal that no longer exists.
    /// </summary>
    private async Task LowerParentBudgetsAsync(Guid userId, Category category)
    {
        if (string.IsNullOrEmpty(category.Parent))
        {
            return;
        }

        var budgets = await userDataContext.Budgets.Where(b => b.UserID == userId).ToListAsync();
        foreach (
            var childBudget in budgets.Where(b =>
                b.Category.Equals(category.Value, StringComparison.InvariantCultureIgnoreCase)
            )
        )
        {
            var parentBudget = budgets.FirstOrDefault(b =>
                b.Category.Equals(category.Parent, StringComparison.InvariantCultureIgnoreCase)
                && b.Month.Year == childBudget.Month.Year
                && b.Month.Month == childBudget.Month.Month
            );
            if (parentBudget != null)
            {
                parentBudget.Limit = Math.Max(0, parentBudget.Limit - childBudget.Limit);
            }
        }
    }

    private async Task RenameGoalCategoryAsync(ApplicationUser userData, Goal goal)
    {
        var category = goal.Category!;
        var value = GetAvailableCategoryValue(
            goal.Name,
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
            value.Equals(GoalsParentCategory, StringComparison.OrdinalIgnoreCase)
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

    /// <summary>
    /// An existing category can track a goal when it is a custom expense category without
    /// subcategories that no other goal uses.
    /// </summary>
    private Category GetLinkableCategory(ApplicationUser userData, Guid categoryId)
    {
        var category = userData.TransactionCategories.FirstOrDefault(c => c.ID == categoryId);
        if (
            category == null
            || !category.CategoryType.Equals(
                TransactionCategoryTypes.Expense,
                StringComparison.OrdinalIgnoreCase
            )
            || userData.TransactionCategories.Any(c =>
                c.Parent.Equals(category.Value, StringComparison.OrdinalIgnoreCase)
            )
            || userData.Goals.Any(g => g.CategoryID == categoryId)
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["GoalCategoryInvalidLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["GoalCategoryInvalidError"]);
        }

        return category;
    }

    /// <summary>
    /// For goals with a category, what has been spent in the category in total and in the
    /// current month, counted the same way as on the budgets page. Spending is stored as negative
    /// amounts, so it is flipped to count as progress, and money coming back reduces it.
    /// </summary>
    private async Task<
        Dictionary<Guid, (decimal Total, decimal ThisMonth)>
    > GetCategoryProgressAsync(Guid userId, IEnumerable<Goal> goals, DateOnly asOfDate)
    {
        var categoryGoals = goals.Where(g => g.Category != null).ToList();
        if (categoryGoals.Count == 0)
        {
            return [];
        }

        var transactions = await CategorySpendHelpers
            .QueryBudgetedTransactions(userDataContext, userId)
            .Where(t => t.Date <= asOfDate && (t.Category != null || t.Subcategory != null))
            .Select(t => new
            {
                t.Category,
                t.Subcategory,
                t.Date,
                t.Amount,
            })
            .ToListAsync();

        return categoryGoals.ToDictionary(
            g => g.ID,
            g =>
            {
                var matching = transactions
                    .Where(t =>
                        CategorySpendHelpers.CountsTowardCategory(
                            t.Category,
                            t.Subcategory,
                            g.Category!.Value
                        )
                    )
                    .ToList();

                return (
                    -matching.Sum(t => t.Amount),
                    -matching
                        .Where(t => t.Date.Year == asOfDate.Year && t.Date.Month == asOfDate.Month)
                        .Sum(t => t.Amount)
                );
            }
        );
    }

    private DateOnly EstimateGoalCompleteDate(
        Goal goal,
        DateOnly asOfDate,
        decimal categoryContributions,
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
        decimal categoryContributions,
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

        decimal totalBalance = GoalProgressHelpers.GetCurrentAmount(
            goal,
            asOfDate,
            categoryContributions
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
                t.Date <= asOfDate
                && t.Date.Year == asOfDate.Year
                && t.Date.Month == asOfDate.Month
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
