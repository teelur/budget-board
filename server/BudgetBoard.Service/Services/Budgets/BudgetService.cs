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

public partial class BudgetService(
    ILogger<IBudgetService> logger,
    UserDataContext userDataContext,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : IBudgetService
{
    /// <inheritdoc />
    public async Task CreateBudgetsAsync(
        Guid userGuid,
        IEnumerable<IBudgetCreateRequest> requests,
        bool autoManageParents = false
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);

        int newBudgetsCount = 0;
        List<string> errors = [];
        foreach (var request in requests)
        {
            var error = TryAddBudget(userData, request, allCategories, out var newBudget);
            if (error != null)
            {
                errors.Add(error);
                continue;
            }
            newBudgetsCount++;

            if (
                autoManageParents
                && !TransactionCategoriesHelpers.GetIsParentCategory(
                    request.Category,
                    allCategories
                )
            )
            {
                var parentCategory = TransactionCategoriesHelpers.GetParentCategory(
                    request.Category,
                    allCategories
                );

                var parentBudgetAlreadyExists = userData.Budgets.Any(b =>
                    b.Month.Month == request.Month.Month
                    && b.Month.Year == request.Month.Year
                    && b.Category.Equals(parentCategory, StringComparison.OrdinalIgnoreCase)
                );

                if (parentBudgetAlreadyExists)
                {
                    UpdateParentBudgetLimit(parentCategory, newBudget!, userData);
                    continue;
                }

                var parentBudgetRequest = new BudgetCreateRequest
                {
                    Month = request.Month,
                    Category = parentCategory,
                    Limit = GetBudgetChildrenLimit(parentCategory, request.Month, userData),
                };

                error = TryAddBudget(
                    userData,
                    parentBudgetRequest,
                    allCategories,
                    out var newParentBudget
                );
                if (error != null)
                {
                    errors.Add(error);
                    continue;
                }
                newParentBudget!.AutoUpdateLimit = GetAutoUpdateLimitForCreatedParent(
                    userData,
                    parentCategory,
                    request.Month
                );
                newBudgetsCount++;
            }
        }

        BudgetHelpers.SyncAutoUpdatedLimits(userData, allCategories);

        await userDataContext.SaveChangesAsync();
        if (errors.Count > 0)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["BudgetCreateCompletedWithErrorsLog", newBudgetsCount, errors.Count]
            );
            throw new BudgetBoardServiceException(
                responseLocalizer["BudgetCreateCompletedWithErrorsError", string.Join('\n', errors)]
            );
        }
        else
        {
            logger.LogInformation(
                "{LogMessage}",
                logLocalizer["BudgetCreateCompletedLog", newBudgetsCount]
            );
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IBudgetResponse>> ReadBudgetsAsync(
        Guid userGuid,
        DateOnly month
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);

        var budgets = userData
            .Budgets.Where(b => b.Month.Month == month.Month && b.Month.Year == month.Year)
            .ToList();

        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);

        var rolloverBudgets = budgets.Where(b => b.RolloverStartMonth.HasValue).ToList();

        if (rolloverBudgets.Count == 0)
        {
            return budgets.Select(b => new BudgetResponse(b)).ToList();
        }

        var budgetsByCategoryMonth = userData
            .Budgets.GroupBy(b => GetCategoryMonthKey(b.Category, b.Month))
            .ToDictionary(g => g.Key, g => g.First());

        // Rollover can only accumulate from months that have budgets, starting no earlier than the
        // earliest start month, and only from months before the one being read.
        var earliestBudgetMonth = userData.Budgets.Min(b => b.Month);
        var earliestStartMonth = rolloverBudgets.Min(b => b.RolloverStartMonth!.Value);
        var spendFrom = StartOfMonth(
            earliestStartMonth > earliestBudgetMonth ? earliestStartMonth : earliestBudgetMonth
        );
        var spendTo = StartOfMonth(month).AddMonths(-1);
        var categorySpendMap =
            spendFrom <= spendTo
                ? await BuildCategorySpendMapAsync(userData.Id, spendFrom, spendTo)
                : [];

        var rollovers = rolloverBudgets.ToDictionary(
            b => b.ID,
            b =>
                CalculateRollover(
                    b,
                    earliestBudgetMonth,
                    budgetsByCategoryMonth,
                    categorySpendMap,
                    allCategories
                )
        );

        // Rollover is on for either a parent or its children, never both. A parent without its own
        // rollover shows the sum of its children's.
        return budgets
            .Select(b =>
            {
                if (
                    b.RolloverStartMonth.HasValue
                    || !TransactionCategoriesHelpers.GetIsParentCategory(b.Category, allCategories)
                )
                {
                    return new BudgetResponse(b, rollovers.GetValueOrDefault(b.ID));
                }

                var childrenRollover = rolloverBudgets
                    .Where(child =>
                        TransactionCategoriesHelpers
                            .GetParentCategory(child.Category, allCategories)
                            .Equals(b.Category, StringComparison.OrdinalIgnoreCase)
                    )
                    .Sum(child => rollovers[child.ID]);

                return new BudgetResponse(b, childrenRollover);
            })
            .ToList();
    }

    /// <inheritdoc />
    public async Task UpdateBudgetAsync(Guid userGuid, IBudgetUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var budget = GetBudgetById(userData, request.ID);

        budget.Limit = request.Limit;

        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        var isParent = TransactionCategoriesHelpers.GetIsParentCategory(
            budget.Category,
            allCategories
        );

        ChangeRolloverStartMonth(userData, budget, request.RolloverStartMonth, allCategories);

        if (isParent && request.AutoUpdateLimit.HasValue)
        {
            budget.AutoUpdateLimit = request.AutoUpdateLimit.Value;
        }
        BudgetHelpers.SyncAutoUpdatedLimits(userData, allCategories);

        if (isParent)
        {
            EnsureChildrenFitWithinLimit(userData, budget);
        }
        else
        {
            RaiseParentLimitToCoverChildren(userData, budget, allCategories);
        }

        await userDataContext.SaveChangesAsync();
    }

    private void EnsureChildrenFitWithinLimit(ApplicationUser userData, Budget parentBudget)
    {
        var childBudgetsLimitTotal = GetBudgetChildrenLimit(
            parentBudget.Category,
            parentBudget.Month,
            userData
        );

        if (
            BudgetHasChildren(userData, parentBudget)
            && childBudgetsLimitTotal > parentBudget.Limit
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["BudgetUpdateParentLimitErrorLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["BudgetUpdateParentLimitError"]
            );
        }
    }

    private void RaiseParentLimitToCoverChildren(
        ApplicationUser userData,
        Budget childBudget,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        var parentCategory = TransactionCategoriesHelpers.GetParentCategory(
            childBudget.Category,
            allCategories
        );
        if (string.IsNullOrWhiteSpace(parentCategory))
        {
            return;
        }

        var parentBudget = userData.Budgets.SingleOrDefault(b =>
            b.Category.Equals(parentCategory, StringComparison.OrdinalIgnoreCase)
            && b.Month.Month == childBudget.Month.Month
            && b.Month.Year == childBudget.Month.Year
        );
        var childBudgetsLimitTotal = GetBudgetChildrenLimit(
            parentCategory,
            childBudget.Month,
            userData
        );

        if (parentBudget == null)
        {
            // Budgets created before v2.2.0 may have no parent budget.
            AddParentBudget(userData, parentCategory, childBudget.Month, childBudgetsLimitTotal);
        }
        else if (childBudgetsLimitTotal > parentBudget.Limit)
        {
            parentBudget.Limit = childBudgetsLimitTotal;
        }
    }

    private void AddParentBudget(
        ApplicationUser userData,
        string parentCategory,
        DateOnly month,
        decimal limit
    )
    {
        userDataContext.Budgets.Add(
            new Budget
            {
                Month = month,
                Category = parentCategory,
                Limit = limit,
                AutoUpdateLimit = GetAutoUpdateLimitForCreatedParent(
                    userData,
                    parentCategory,
                    month
                ),
                UserID = userData.Id,
            }
        );
    }

    /// <inheritdoc />
    public async Task DeleteBudgetAsync(Guid userGuid, Guid budgetGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var budget = GetBudgetById(userData, budgetGuid);

        userDataContext.Budgets.Remove(budget);

        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        if (TransactionCategoriesHelpers.GetIsParentCategory(budget.Category, allCategories))
        {
            var childBudgetsForMonth = GetChildBudgetsForMonth(
                userData,
                budget.Category,
                budget.Month
            );

            foreach (var childBudget in childBudgetsForMonth)
            {
                userDataContext.Budgets.Remove(childBudget);
            }
        }
        else
        {
            userData.Budgets.Remove(budget);
            BudgetHelpers.SyncAutoUpdatedLimits(userData, allCategories);
        }

        await userDataContext.SaveChangesAsync();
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
                    .Include(u => u.Budgets)
                    .Include(u => u.TransactionCategories)
                    .Include(u => u.UserSettings)
        );
    }

    private Budget GetBudgetById(ApplicationUser userData, Guid budgetGuid)
    {
        var budget = userData.Budgets.SingleOrDefault(b => b.ID == budgetGuid);
        if (budget == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["BudgetNotFoundLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["BudgetNotFoundError"]);
        }

        return budget;
    }

    private string? TryAddBudget(
        ApplicationUser userData,
        IBudgetCreateRequest request,
        IEnumerable<ITransactionCategoryResponse> allCategories,
        out Budget? newBudget
    )
    {
        newBudget = null;
        if (
            allCategories.All(c =>
                !c.Value.Equals(request.Category, StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["BudgetCreateCategoryNotFoundLog", request.Category]
            );
            return responseLocalizer["BudgetCreateCategoryNotFoundError", request.Category];
        }

        var budgetForCategoryAlreadyExists = userData.Budgets.Any(b =>
            b.Month.Month == request.Month.Month
            && b.Month.Year == request.Month.Year
            && b.Category.Equals(request.Category, StringComparison.OrdinalIgnoreCase)
        );

        if (budgetForCategoryAlreadyExists)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer[
                    "BudgetCreateDuplicateLog",
                    request.Category,
                    request.Month.ToString("yyyy-MM")
                ]
            );
            return responseLocalizer[
                "BudgetCreateDuplicateError",
                request.Category,
                request.Month.ToString("yyyy-MM")
            ];
        }

        newBudget = new Budget
        {
            Month = request.Month,
            Category = request.Category,
            Limit = request.Limit,
            // Rollover can't be on for both a parent and its children, so it's dropped on conflict.
            RolloverStartMonth = HasRolloverConflict(
                userData,
                request.Category,
                request.Month,
                allCategories
            )
                ? null
                : NormalizeToMonth(request.RolloverStartMonth)
                    ?? GetInheritedRolloverStartMonth(userData, request.Category, request.Month),
            AutoUpdateLimit = GetInheritedAutoUpdateLimit(
                userData,
                request.Category,
                request.Month
            ),
            UserID = userData.Id,
        };

        userDataContext.Budgets.Add(newBudget);
        return null;
    }

    private static List<Budget> GetChildBudgetsForMonth(
        ApplicationUser userData,
        string parentCategory,
        DateOnly monthDate
    )
    {
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        var childBudgets = userData.Budgets.Where(b =>
            !TransactionCategoriesHelpers.GetIsParentCategory(b.Category, allCategories)
            && TransactionCategoriesHelpers
                .GetParentCategory(b.Category, allCategories)
                .Equals(parentCategory, StringComparison.OrdinalIgnoreCase)
        );

        List<Budget> childBudgetsForMonth =
        [
            .. childBudgets
                .Where(b => b.Month.Month == monthDate.Month && b.Month.Year == monthDate.Year)
                .DistinctBy(b => b.Category.ToLowerInvariant()),
        ];

        return childBudgetsForMonth;
    }

    private static bool BudgetHasChildren(ApplicationUser userData, Budget budget) =>
        GetChildBudgetsForMonth(userData, budget.Category, budget.Month).Count > 0;

    private static decimal GetBudgetChildrenLimit(
        string parentCategory,
        DateOnly date,
        ApplicationUser userData
    ) => GetChildBudgetsForMonth(userData, parentCategory, date).Sum(b => b.Limit);

    private static (string Category, int Year, int Month) GetCategoryMonthKey(
        string category,
        DateOnly month
    ) => (category.ToLowerInvariant(), month.Year, month.Month);

    private static DateOnly? NormalizeToMonth(DateOnly? date) =>
        date.HasValue ? StartOfMonth(date.Value) : null;

    private static DateOnly StartOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    /// <summary>
    /// A new budget keeps the auto-update setting of the most recent earlier budget for its category.
    /// </summary>
    private static bool GetInheritedAutoUpdateLimit(
        ApplicationUser userData,
        string category,
        DateOnly month
    ) => GetMostRecentEarlierBudget(userData, category, month)?.AutoUpdateLimit ?? false;

    /// <summary>
    /// A parent budget created on the user's behalf from its subcategories was never given a limit of
    /// its own, so it follows them unless an earlier budget for the category says otherwise.
    /// </summary>
    private static bool GetAutoUpdateLimitForCreatedParent(
        ApplicationUser userData,
        string parentCategory,
        DateOnly month
    ) => GetMostRecentEarlierBudget(userData, parentCategory, month)?.AutoUpdateLimit ?? true;

    private static Budget? GetMostRecentEarlierBudget(
        ApplicationUser userData,
        string category,
        DateOnly month
    ) =>
        userData
            .Budgets.Where(b =>
                b.Category.Equals(category, StringComparison.OrdinalIgnoreCase)
                && NormalizeToMonth(b.Month) < NormalizeToMonth(month)
            )
            .OrderByDescending(b => b.Month)
            .FirstOrDefault();

    private static void UpdateParentBudgetLimit(
        string parentCategory,
        Budget childBudget,
        ApplicationUser userData
    )
    {
        var parentBudget = userData.Budgets.Single(b =>
            b.Category.Equals(parentCategory, StringComparison.OrdinalIgnoreCase)
            && b.Month.Month == childBudget.Month.Month
            && b.Month.Year == childBudget.Month.Year
        );

        // A parent budget cannot have a limit less than the sum of its children.
        if (parentBudget.Limit < parentBudget.Limit + childBudget.Limit)
        {
            parentBudget.Limit += childBudget.Limit;
        }
    }
}
