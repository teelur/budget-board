namespace BudgetBoard.Database.Models;

/// <summary>
/// The order in which a pay off goal targets its debts.
/// </summary>
[LowercaseText]
public enum GoalPayoffStrategy
{
    Snowball,
    Avalanche,
}
