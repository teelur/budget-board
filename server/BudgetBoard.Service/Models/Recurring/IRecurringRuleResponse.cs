namespace BudgetBoard.Service.Models;

public interface IRecurringRuleResponse
{
    Guid ID { get; }
    Guid AccountID { get; }
    string AccountName { get; }
    string? MerchantName { get; }
    string? Category { get; }
    string? Subcategory { get; }
    RecurringCadence Cadence { get; }
    DateOnly StartDate { get; }
    DateOnly? EndDate { get; }
    bool IsActive { get; }
    string AmountMode { get; }
    decimal Amount { get; }
    int? GracePeriodDays { get; }
    int MatchedTransactionCount { get; }

    /// <summary>
    /// The first due date from today that is neither paid nor skipped.
    /// </summary>
    DateOnly? NextOccurrenceDate { get; }

    /// <summary>
    /// The latest payments and the next one, oldest first.
    /// </summary>
    IReadOnlyList<RecurringPaymentResponse> Payments { get; }

    /// <summary>
    /// What the next payment is expected to be.
    /// </summary>
    decimal EstimatedAmount { get; }

    /// <summary>
    /// The end of the likely range closest to zero.
    /// </summary>
    decimal SmallestAmount { get; }

    /// <summary>
    /// The end of the likely range furthest from zero.
    /// </summary>
    decimal LargestAmount { get; }

    /// <summary>
    /// Whether the range comes from linked payments, not a rough guess.
    /// </summary>
    bool IsRangeFromHistory { get; }

    /// <summary>
    /// The latest payment, if it differs from a fixed amount.
    /// </summary>
    decimal? ChangedAmount { get; }
}
