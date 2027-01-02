namespace BudgetBoard.Service.Models;

public class RecurringPaymentResponse
{
    public DateOnly DueDate { get; set; }
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// Whether an unpaid payment has a clear match that is not linked to the rule yet.
    /// </summary>
    public bool HasUnlinkedMatch { get; set; }
}
