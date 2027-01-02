using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class TransactionResponse : ITransactionResponse
{
    public Guid ID { get; set; } = Guid.Empty;
    public string? SyncID { get; set; } = null;
    public decimal Amount { get; set; } = 0.0M;
    public DateOnly Date { get; set; } = DateOnly.MinValue;
    public string? Category { get; set; } = null;
    public string? Subcategory { get; set; } = null;
    public string? MerchantName { get; set; } = null;
    public bool Pending { get; set; } = false;
    public DateTime? Deleted { get; set; } = null;
    public string Notes { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public Guid AccountID { get; set; } = Guid.Empty;
    public IReadOnlyList<string> Tags { get; set; } = [];
    public Guid? RecurringRuleID { get; set; } = null;
    public Guid? LinkedTransactionID { get; set; } = null;
    public string? LinkedAccountName { get; set; } = null;
    public DateOnly? LinkedDate { get; set; } = null;
    public decimal? LinkedAmount { get; set; } = null;
    public string? LinkedMerchantName { get; set; } = null;
    public bool ExcludedFromTotals { get; set; } = false;

    public TransactionResponse(Transaction transaction)
    {
        ID = transaction.ID;
        SyncID = transaction.SyncID;
        Amount = transaction.Amount;
        Date = transaction.Date;
        Category = transaction.Category;
        Subcategory = transaction.Subcategory;
        MerchantName = transaction.MerchantName;
        Deleted = transaction.Deleted;
        Notes = transaction.Notes;
        AccountName = transaction.Account?.Name ?? string.Empty;
        Source = EnumText<TransactionSource>.From(transaction.Source);
        AccountID = transaction.AccountID;
        RecurringRuleID = transaction.RecurringRuleID;
        Tags =
        [
            .. transaction
                .TransactionTags.Where(transactionTag => transactionTag.Tag != null)
                .Select(transactionTag => transactionTag.Tag!.Value)
                .OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase),
        ];

        var linkedTransaction =
            transaction.SourceTransactionLink?.TargetTransaction
            ?? transaction.TargetTransactionLink?.SourceTransaction;
        if (linkedTransaction != null)
        {
            LinkedTransactionID = linkedTransaction.ID;
            LinkedAccountName = linkedTransaction.Account?.Name;
            LinkedDate = linkedTransaction.Date;
            LinkedAmount = linkedTransaction.Amount;
            LinkedMerchantName = linkedTransaction.MerchantName;
        }
    }
}
