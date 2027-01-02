using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;

namespace BudgetBoard.Service.Helpers;

internal static class CategorySpendHelpers
{
    /// <summary>
    /// The transactions the budgets page counts as spending: hidden accounts, deleted
    /// transactions and the hide-from-budgets category are excluded.
    /// </summary>
    internal static IQueryable<Transaction> QueryBudgetedTransactions(
        UserDataContext userDataContext,
        Guid userId
    ) =>
        userDataContext
            .Transactions.NotDeleted()
            .Where(t =>
                t.Account!.UserID == userId
                && t.Account.HideTransactions == false
                && t.Category != TransactionCategoriesConstants.HideFromBudgetsCategory
            );

    /// <summary>
    /// A transaction counts toward both its category and its subcategory, the same as on the
    /// budgets page.
    /// </summary>
    internal static bool CountsTowardCategory(
        string? category,
        string? subcategory,
        string value
    ) =>
        (category ?? string.Empty).Equals(value, StringComparison.OrdinalIgnoreCase)
        || (subcategory ?? string.Empty).Equals(value, StringComparison.OrdinalIgnoreCase);
}
