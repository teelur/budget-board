using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public partial class GoalService
{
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
    private async Task UpdateGoalBudgetAsync(Guid userId, Goal goal, DateOnly today, decimal limit)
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
            b.Category.Equals(goal.Category.Value, StringComparison.OrdinalIgnoreCase)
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
                b.UserID == userId && b.Month == month && b.Category == goal.Category.Value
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
}
