namespace BudgetBoard.Service.Models;

public class GoalCreateRequest : IGoalCreateRequest
{
    public required string Name { get; set; }
    public DateOnly? CompleteDate { get; set; } = null;
    public required decimal Amount { get; set; } = 0.0M;
    public bool ApplyExistingBalanceTowardsGoal { get; set; } = false;
    public decimal? MonthlyContribution { get; set; } = null;
    public required IEnumerable<Guid> AccountIds { get; set; } = [];
    public string? PayoffStrategy { get; set; } = null;

    /// <summary>
    /// Creates a new category with this name to track the goal.
    /// </summary>
    public string? CategoryName { get; set; } = null;
}
