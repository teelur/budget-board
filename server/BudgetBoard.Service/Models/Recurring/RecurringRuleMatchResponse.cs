namespace BudgetBoard.Service.Models;

public class RecurringRuleMatchResponse
{
    public Guid TransactionID { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Amount { get; set; }
    public string? MerchantName { get; set; }
    public bool IsClearMatch { get; set; }
    public string Reason { get; set; } = string.Empty;
}
