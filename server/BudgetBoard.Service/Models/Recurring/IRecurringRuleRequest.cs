namespace BudgetBoard.Service.Models;

public interface IRecurringRuleRequest
{
    Guid AccountID { get; }
    string? MerchantName { get; }
    string? Category { get; }
    string? Subcategory { get; }
    RecurringCadence Cadence { get; }
    DateOnly StartDate { get; }
    DateOnly? EndDate { get; }
    bool IsActive { get; }
    string AmountMode { get; }
    decimal Amount { get; }

    /// <summary>
    /// How many days after its due date a payment is still on time, or null for the usual number.
    /// </summary>
    int? GracePeriodDays { get; }
}
