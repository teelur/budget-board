namespace BudgetBoard.Service.Models;

public interface ITransactionResponse
{
    Guid ID { get; }
    string? SyncID { get; }
    decimal Amount { get; }
    DateOnly Date { get; }
    string? Category { get; }
    string? Subcategory { get; }
    string? MerchantName { get; }
    bool Pending { get; }
    DateTime? Deleted { get; }
    string Notes { get; }
    string AccountName { get; }
    string Source { get; }
    Guid AccountID { get; }
    IReadOnlyList<string> Tags { get; }
    Guid? RecurringRuleID { get; }
    Guid? LinkedTransactionID { get; }
    string? LinkedAccountName { get; }
    DateOnly? LinkedDate { get; }
    decimal? LinkedAmount { get; }
    string? LinkedMerchantName { get; }
    bool ExcludedFromTotals { get; }
}
