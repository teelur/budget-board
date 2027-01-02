namespace BudgetBoard.Service.Models;

public class RecurringForecastOccurrenceResponse
{
    public Guid RuleID { get; set; }

    /// <summary>
    /// The due date.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// The day the amount counts toward: the due date, or today once that has passed.
    /// </summary>
    public DateOnly ExpectedDate { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal SmallestAmount { get; set; }
    public decimal LargestAmount { get; set; }
    public bool IsRangeFromHistory { get; set; }
    public string? MerchantName { get; set; }
    public Guid AccountID { get; set; }
    public string AccountName { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? Subcategory { get; set; }
}
