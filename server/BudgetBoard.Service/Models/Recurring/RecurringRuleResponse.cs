using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.Service.Models;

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
