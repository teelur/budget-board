namespace BudgetBoard.Service.Models;

public class RecurringRuleCreateRequest : IRecurringRuleRequest
{
    public Guid AccountID { get; set; }
    public List<Guid> TransactionIDs { get; set; } = [];
    public string? MerchantName { get; set; }
    public string? Category { get; set; }
    public string? Subcategory { get; set; }
    public RecurringCadence Cadence { get; set; } = RecurringCadenceSerializer.CreateDefault();
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsActive { get; set; } = true;
    public string AmountMode { get; set; } = RecurringAmountModeValues.Fixed;
    public decimal Amount { get; set; }
    public int? GracePeriodDays { get; set; }
}
