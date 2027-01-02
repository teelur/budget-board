namespace BudgetBoard.Database.Models;

public class Goal
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required string Name { get; set; }

    /// <summary>
    /// The target completion date for the goal, if any.
    /// </summary>
    public DateOnly? CompleteDate { get; set; } = null;

    public required decimal Amount { get; set; }

    /// <summary>
    /// The initial amount when the goal was created.
    /// </summary>
    public required decimal InitialAmount { get; set; }

    public decimal? MonthlyContribution { get; set; } = null;

    /// <summary>
    /// The date the goal was completed, if any.
    /// </summary>
    public DateOnly? Completed { get; set; } = null;

    /// <summary>
    /// How a pay off goal orders its debts; null if the goal does not use a strategy.
    /// </summary>
    public GoalPayoffStrategy? PayoffStrategy { get; set; } = null;

    public ICollection<Account> Accounts { get; set; } = [];

    /// <summary>
    /// Identifier for the custom transaction category that tracks contributions to the goal, if any.
    /// </summary>
    public Guid? CategoryID { get; set; } = null;

    public Category? Category { get; set; } = null;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
