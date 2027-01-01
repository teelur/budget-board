namespace BudgetBoard.Database.Models;

public enum RecurringAmountMode
{
    Fixed,

    /// <summary>
    /// Determines the amount automatically from matching transactions.
    /// </summary>
    Automatic,
}
