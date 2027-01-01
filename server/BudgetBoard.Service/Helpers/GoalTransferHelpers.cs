using BudgetBoard.Database.Data;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.Service.Helpers;

internal static class GoalTransferHelpers
{
    /// <summary>
    /// The sides of linked transfers that budgets and trends leave out. Both sides of a linked
    /// transfer cancel each other out, but money moved into a goal should show on the goal's budget
    /// line. So when both sides are in a goal's category and only one of them is in the goal's own
    /// accounts, that one is left out. All other linked transfers count on both sides.
    /// The transactions themselves are not changed, so unlinking needs no cleanup.
    /// </summary>
    internal static async Task<HashSet<Guid>> GetExcludedTransactionIdsAsync(
        UserDataContext userDataContext,
        Guid userId
    )
    {
        var goals = await userDataContext
            .Goals.Where(g => g.UserID == userId && g.CategoryID != null && g.Accounts.Any())
            .Select(g => new
            {
                Category = g.Category!.Value,
                AccountIds = g.Accounts.Select(a => a.ID).ToList(),
            })
            .ToListAsync();
        if (goals.Count == 0)
        {
            return [];
        }

        var transfers = await CategorySpendHelpers
            .QueryBudgetedTransactions(userDataContext, userId)
            .Where(t => t.SourceTransactionLink != null || t.TargetTransactionLink != null)
            .Select(t => new
            {
                t.ID,
                t.Category,
                t.Subcategory,
                t.AccountID,
                LinkedID = (Guid?)t.SourceTransactionLink!.TargetTransactionID
                    ?? (Guid?)t.TargetTransactionLink!.SourceTransactionID,
            })
            .ToListAsync();
        var transfersById = transfers.ToDictionary(t => t.ID);

        return transfers
            .Where(t =>
                t.LinkedID != null
                // A side that is hidden or deleted is not counted, so the other one has to stay.
                && transfersById.TryGetValue(t.LinkedID.Value, out var linked)
                && goals.Any(g =>
                    g.AccountIds.Contains(t.AccountID)
                    && !g.AccountIds.Contains(linked.AccountID)
                    && CategorySpendHelpers.CountsTowardCategory(
                        t.Category,
                        t.Subcategory,
                        g.Category
                    )
                    && CategorySpendHelpers.CountsTowardCategory(
                        linked.Category,
                        linked.Subcategory,
                        g.Category
                    )
                )
            )
            .Select(t => t.ID)
            .ToHashSet();
    }
}
