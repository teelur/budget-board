using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class BudgetResponse : IBudgetResponse
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public DateOnly Month { get; set; } = DateOnly.MinValue;
    public string Category { get; set; } = string.Empty;
    public decimal Limit { get; set; } = 0;
    public DateOnly? RolloverStartMonth { get; set; } = null;

    /// <summary>
    /// The balance accumulated from the rollover start month up to this budget's month.
    /// Negative when earlier months were overspent.
    /// </summary>
    public decimal Rollover { get; set; } = 0;
    public bool AutoUpdateLimit { get; set; } = false;
    public Guid UserID { get; set; } = Guid.NewGuid();

    public BudgetResponse(Budget budget, decimal rollover = 0)
    {
        ID = budget.ID;
        Month = budget.Month;
        Category = budget.Category;
        Limit = budget.Limit;
        RolloverStartMonth = budget.RolloverStartMonth;
        Rollover = rollover;
        AutoUpdateLimit = budget.AutoUpdateLimit;
        UserID = budget.UserID;
    }
}
