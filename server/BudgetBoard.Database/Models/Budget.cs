namespace BudgetBoard.Database.Models;

public class Budget
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required DateOnly Month { get; set; }

    public required string Category { get; set; }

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

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
