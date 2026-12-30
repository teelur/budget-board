namespace BudgetBoard.Database.Models;

/// <summary>
/// The order in which a pay off goal targets its debts.
/// </summary>
public static class GoalPayoffStrategy
{
    public const string Snowball = "snowball";
    public const string Avalanche = "avalanche";

    public static bool IsValid(string strategy) => strategy is Snowball or Avalanche;
}
