using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.Service.Models;

public static class RecurringAmountModeValues
{
    public const string Fixed = "Fixed";
    public const string Automatic = "Automatic";
}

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

public interface IRecurringRuleUpdateRequest : IRecurringRuleRequest
{
    Guid ID { get; }
}

public class RecurringRuleUpdateRequest : RecurringRuleCreateRequest, IRecurringRuleUpdateRequest
{
    public Guid ID { get; set; }
}

public class RecurringRulePreviewRequest : RecurringRuleCreateRequest
{
    /// <summary>
    /// The rule being edited, or null for a new rule.
    /// </summary>
    public Guid? ID { get; set; }
}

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

public class RecurringRuleResponse : IRecurringRuleResponse
{
    public Guid ID { get; set; }
    public Guid AccountID { get; set; }
    public string AccountName { get; set; } = string.Empty;
    public string? MerchantName { get; set; }
    public string? Category { get; set; }
    public string? Subcategory { get; set; }
    public RecurringCadence Cadence { get; set; } = new();
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsActive { get; set; }
    public string AmountMode { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public int? GracePeriodDays { get; set; }
    public int MatchedTransactionCount { get; set; }
    public DateOnly? NextOccurrenceDate { get; set; }
    public IReadOnlyList<RecurringPaymentResponse> Payments { get; set; } = [];
    public decimal EstimatedAmount { get; set; }
    public decimal SmallestAmount { get; set; }
    public decimal LargestAmount { get; set; }
    public bool IsRangeFromHistory { get; set; }
    public decimal? ChangedAmount { get; set; }

    public RecurringRuleResponse(
        RecurringRule rule,
        DateOnly today,
        DateOnly? nextOccurrenceDate,
        IReadOnlyList<RecurringPaymentResponse> payments,
        IStringLocalizer<ResponseStrings> responseLocalizer
    )
    {
        ID = rule.ID;
        AccountID = rule.AccountID;
        AccountName = rule.Account?.Name ?? string.Empty;
        MerchantName = rule.MerchantName;
        Category = rule.Category;
        Subcategory = rule.Subcategory;
        Cadence = RecurringCadenceSerializer.Deserialize(rule.Cadence, responseLocalizer);
        StartDate = rule.StartDate;
        EndDate = rule.EndDate;
        IsActive = rule.IsActive;
        AmountMode = rule.AmountMode.ToString();
        Amount = rule.Amount;
        GracePeriodDays = rule.GracePeriodDays;
        MatchedTransactionCount = rule.Transactions.Count(transaction =>
            transaction.Deleted is null
        );
        NextOccurrenceDate = nextOccurrenceDate;
        Payments = payments;

        var estimate = RecurringAmountEstimator.Estimate(
            rule,
            NextOccurrenceDate ?? today,
            RecurringRuleOccurrenceCalculator.GetGapDays(Cadence)
        );
        EstimatedAmount = estimate.Amount;
        SmallestAmount = estimate.Smallest;
        LargestAmount = estimate.Largest;
        IsRangeFromHistory = estimate.IsRangeFromHistory;
        ChangedAmount = RecurringAmountEstimator.GetChangedAmount(rule);
    }
}

public class RecurringPaymentResponse
{
    public DateOnly DueDate { get; set; }
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// Whether an unpaid payment has a clear match that is not linked to the rule yet.
    /// </summary>
    public bool HasUnlinkedMatch { get; set; }
}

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

public class RecurringRuleTransactionResponse(Transaction transaction)
{
    public Guid ID { get; set; } = transaction.ID;
    public DateOnly Date { get; set; } = transaction.Date;
    public decimal Amount { get; set; } = transaction.Amount;
    public string? MerchantName { get; set; } = transaction.MerchantName;
}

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

public class RecurringRulePreviewResponse
{
    /// <summary>
    /// Unlinked past transactions that match, or might match, newest first. Saving a new rule links
    /// the clear ones.
    /// </summary>
    public IReadOnlyList<RecurringRuleMatchResponse> Matches { get; set; } = [];
    public decimal EstimatedAmount { get; set; }
    public decimal SmallestAmount { get; set; }
    public decimal LargestAmount { get; set; }
    public bool IsRangeFromHistory { get; set; }
}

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
