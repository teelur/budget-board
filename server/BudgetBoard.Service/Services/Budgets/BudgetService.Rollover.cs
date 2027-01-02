using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public partial class BudgetService
{
    private void ChangeRolloverStartMonth(
        ApplicationUser userData,
        Budget budget,
        DateOnly? requestedStartMonth,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        var rolloverStartMonth = NormalizeToMonth(requestedStartMonth);
        if (rolloverStartMonth == budget.RolloverStartMonth)
        {
            return;
        }

        if (
            rolloverStartMonth.HasValue
            && HasRolloverConflict(userData, budget.Category, budget.Month, allCategories)
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["BudgetRolloverConflictLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["BudgetRolloverConflictError"]);
        }

        SetRolloverFromMonth(userData, budget.Category, budget.Month, rolloverStartMonth);
    }

    /// <summary>
    /// Rollover is a standing setting for the category, so it carries forward to later months.
    /// </summary>
    private static void SetRolloverFromMonth(
        ApplicationUser userData,
        string category,
        DateOnly fromMonth,
        DateOnly? rolloverStartMonth
    )
    {
        var firstMonth = StartOfMonth(fromMonth);
        foreach (
            var budget in userData.Budgets.Where(b =>
                b.Category.Equals(category, StringComparison.OrdinalIgnoreCase)
                && StartOfMonth(b.Month) >= firstMonth
            )
        )
        {
            budget.RolloverStartMonth = rolloverStartMonth;
        }
    }

    /// <summary>
    /// Rollover can be on for a parent category or for its children, but not both, because the
    /// parent's spending already includes its children's and the balance would be counted twice.
    /// Checks the budget's month and every later month, since rollover settings carry forward.
    /// </summary>
    private static bool HasRolloverConflict(
        ApplicationUser userData,
        string category,
        DateOnly month,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        var fromMonth = StartOfMonth(month);
        var isParent = TransactionCategoriesHelpers.GetIsParentCategory(category, allCategories);
        var parentCategory = TransactionCategoriesHelpers.GetParentCategory(
            category,
            allCategories
        );

        return userData.Budgets.Any(b =>
            b.RolloverStartMonth.HasValue
            && StartOfMonth(b.Month) >= fromMonth
            && (
                isParent
                    ? !TransactionCategoriesHelpers.GetIsParentCategory(b.Category, allCategories)
                        && TransactionCategoriesHelpers
                            .GetParentCategory(b.Category, allCategories)
                            .Equals(category, StringComparison.OrdinalIgnoreCase)
                    : b.Category.Equals(parentCategory, StringComparison.OrdinalIgnoreCase)
            )
        );
    }

    /// <summary>
    /// A new budget keeps the rollover setting of the most recent earlier budget for its category,
    /// so enabling rollover once applies to every month after it until it is disabled.
    /// </summary>
    private static DateOnly? GetInheritedRolloverStartMonth(
        ApplicationUser userData,
        string category,
        DateOnly month
    ) => GetMostRecentEarlierBudget(userData, category, month)?.RolloverStartMonth;

    /// <summary>
    /// Totals transaction amounts per category and month, mirroring how the budgets page
    /// attributes spending: a transaction counts toward both its category and its subcategory.
    /// Hidden accounts, deleted transactions and the hide-from-budgets category are excluded.
    /// </summary>
    private async Task<Dictionary<(string, int, int), decimal>> BuildCategorySpendMapAsync(
        Guid userId,
        DateOnly fromMonth,
        DateOnly toMonth
    )
    {
        var start = new DateOnly(fromMonth.Year, fromMonth.Month, 1);
        var end = new DateOnly(toMonth.Year, toMonth.Month, 1).AddMonths(1).AddDays(-1);

        var excludedIds = await GoalTransferHelpers.GetExcludedTransactionIdsAsync(
            userDataContext,
            userId
        );
        var transactions = await CategorySpendHelpers
            .QueryBudgetedTransactions(userDataContext, userId)
            .Where(t => t.Date >= start && t.Date <= end)
            .Select(t => new
            {
                t.ID,
                t.Category,
                t.Subcategory,
                t.Date,
                t.Amount,
            })
            .ToListAsync();

        var spendMap = new Dictionary<(string, int, int), decimal>();

        foreach (var transaction in transactions.Where(t => !excludedIds.Contains(t.ID)))
        {
            var category = transaction.Category ?? string.Empty;
            AddSpend(spendMap, category, transaction.Date, transaction.Amount);

            var subcategory = transaction.Subcategory;
            if (
                !string.IsNullOrEmpty(subcategory)
                && !subcategory.Equals(category, StringComparison.OrdinalIgnoreCase)
            )
            {
                AddSpend(spendMap, subcategory, transaction.Date, transaction.Amount);
            }
        }

        return spendMap;
    }

    private static void AddSpend(
        Dictionary<(string, int, int), decimal> spendMap,
        string category,
        DateOnly date,
        decimal amount
    )
    {
        var key = GetCategoryMonthKey(category, date);
        spendMap[key] = spendMap.GetValueOrDefault(key) + amount;
    }

    /// <summary>
    /// Sums the unspent remainder of every month from the budget's rollover start month up to
    /// (but excluding) its own month. Overspent months contribute a negative amount, so a deficit
    /// carries forward until it is paid back. Months with no budget for the category are skipped,
    /// so spending in an unbudgeted month does not count against the balance.
    /// </summary>
    private static decimal CalculateRollover(
        Budget budget,
        DateOnly earliestBudgetMonth,
        IReadOnlyDictionary<(string, int, int), Budget> budgetsByCategoryMonth,
        IReadOnlyDictionary<(string, int, int), decimal> categorySpendMap,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        var startMonth = budget.RolloverStartMonth!.Value;

        // Expense amounts are stored negative, so they need flipping to count against a limit.
        var sign = IsIncomeCategory(budget.Category, allCategories) ? 1 : -1;

        // Nothing exists before the first budget, so starting earlier just adds empty months.
        var effectiveStart = startMonth > earliestBudgetMonth ? startMonth : earliestBudgetMonth;
        var month = new DateOnly(effectiveStart.Year, effectiveStart.Month, 1);

        var rollover = 0m;

        while (month < budget.Month)
        {
            var key = GetCategoryMonthKey(budget.Category, month);
            if (budgetsByCategoryMonth.TryGetValue(key, out var priorBudget))
            {
                rollover += priorBudget.Limit - (categorySpendMap.GetValueOrDefault(key) * sign);
            }

            month = month.AddMonths(1);
        }

        return rollover;
    }

    private static bool IsIncomeCategory(
        string category,
        IEnumerable<ITransactionCategoryResponse> allCategories
    ) =>
        allCategories
            .FirstOrDefault(c => c.Value.Equals(category, StringComparison.OrdinalIgnoreCase))
            ?.CategoryType.Equals(
                TransactionCategoryTypes.Income,
                StringComparison.OrdinalIgnoreCase
            ) ?? false;
}
