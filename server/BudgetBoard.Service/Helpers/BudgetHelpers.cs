using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;

namespace BudgetBoard.Service.Helpers;

internal static class BudgetHelpers
{
    /// <summary>
    /// Sets the limit of every auto-updating parent budget to the total of its subcategory budgets
    /// for the same month. A parent with no subcategory budgets keeps its limit.
    /// </summary>
    /// <param name="userData">The user whose budgets should be synced.</param>
    /// <param name="allCategories">All categories available to the user.</param>
    internal static void SyncAutoUpdatedLimits(
        ApplicationUser userData,
        IReadOnlyCollection<ITransactionCategory> allCategories
    )
    {
        foreach (var parentBudget in userData.Budgets.Where(b => b.AutoUpdateLimit).ToList())
        {
            var childBudgets = userData
                .Budgets.Where(b =>
                    b.Month.Year == parentBudget.Month.Year
                    && b.Month.Month == parentBudget.Month.Month
                    && !TransactionCategoriesHelpers.GetIsParentCategory(b.Category, allCategories)
                    && TransactionCategoriesHelpers
                        .GetParentCategory(b.Category, allCategories)
                        .Equals(parentBudget.Category, StringComparison.CurrentCultureIgnoreCase)
                )
                .DistinctBy(b => b.Category.ToLowerInvariant())
                .ToList();

            if (childBudgets.Count > 0)
            {
                parentBudget.Limit = childBudgets.Sum(b => b.Limit);
            }
        }
    }
}
