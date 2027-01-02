namespace BudgetBoard.Service.Models;

public interface IBudgetUpdateRequest
{
    Guid ID { get; }
    decimal Limit { get; }
    DateOnly? RolloverStartMonth { get; }

    /// <summary>
    /// Whether the limit should always match the total of the subcategory budgets.
    /// Null leaves the saved setting unchanged. Ignored for subcategories.
    /// </summary>
    bool? AutoUpdateLimit { get; }
}
