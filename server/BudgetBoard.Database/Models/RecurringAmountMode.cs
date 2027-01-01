namespace BudgetBoard.Database.Models;

/// <summary>
/// Defines how the amount for a recurring rule is determined.
/// </summary>
public enum RecurringAmountMode
{
    /// <summary>
    /// Uses the configured fixed amount.
    /// </summary>
    Fixed,

    /// <summary>
    /// Determines the amount automatically from matching transactions.
    /// </summary>
    Automatic,
}
