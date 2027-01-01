namespace BudgetBoard.Database.Models;

/// <summary>
/// Represents a budget for a specific category and month.
/// </summary>
public class Budget
{
    /// <summary>
    /// Unique identifier for the budget.
    /// </summary>
    public Guid ID { get; set; } = Guid.NewGuid();

    /// <summary>
    /// The month the budget applies to.
    /// </summary>
    public required DateOnly Month { get; set; }

    /// <summary>
    /// The category for which the budget is set.
    /// </summary>
    public required string Category { get; set; }

    /// <summary>
    /// The spending limit for the category.
    /// </summary>
    public required decimal Limit { get; set; }

    /// <summary>
    /// The month from which unspent (or overspent) remainders start accumulating into this budget.
    /// Null disables rollover.
    /// </summary>
    public DateOnly? RolloverStartMonth { get; set; } = null;

    /// <summary>
    /// Whether a parent category's limit always matches the total of its subcategory budgets.
    /// Has no effect on subcategories, or on a parent with no subcategory budgets.
    /// </summary>
    public bool AutoUpdateLimit { get; set; } = false;

    /// <summary>
    /// Identifier for the user who owns the budget.
    /// </summary>
    public required Guid UserID { get; set; }

    /// <summary>
    /// Reference to the owning user.
    /// </summary>
    public ApplicationUser? User { get; set; } = null;
}
