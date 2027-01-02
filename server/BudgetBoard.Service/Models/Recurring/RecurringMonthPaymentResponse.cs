namespace BudgetBoard.Service.Models;

public class RecurringMonthPaymentResponse : RecurringPaymentResponse
{
    public Guid RuleID { get; set; }

    /// <summary>
    /// The last day a due payment is on time, if its rule has a grace period.
    /// </summary>
    public DateOnly? GracePeriodEndDate { get; set; }

    /// <summary>
    /// When the payment was made, or null while it is unpaid.
    /// </summary>
    public DateOnly? PaidDate { get; set; }

    /// <summary>
    /// The amount paid, or an estimate while the payment is unpaid.
    /// </summary>
    public decimal Amount { get; set; }
    public decimal SmallestAmount { get; set; }
    public decimal LargestAmount { get; set; }
    public bool IsRangeFromHistory { get; set; }
    public string? MerchantName { get; set; }
    public string AccountName { get; set; } = string.Empty;

    /// <summary>
    /// Whether this is a transfer, or is otherwise left out of budgets.
    /// </summary>
    public bool IsOutsideBudgets { get; set; }
}
