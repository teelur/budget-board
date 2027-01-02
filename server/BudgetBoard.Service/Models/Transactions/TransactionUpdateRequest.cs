using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class TransactionUpdateRequest() : ITransactionUpdateRequest
{
    public Guid ID { get; set; } = Guid.Empty;
    public decimal? Amount { get; set; } = null;
    public DateOnly? Date { get; set; } = null;
    public OptionalField<string?> Category { get; set; } = new OptionalField<string?>();
    public OptionalField<string?> Subcategory { get; set; } = new OptionalField<string?>();
    public OptionalField<string?> MerchantName { get; set; } = new OptionalField<string?>();
    public OptionalField<DateTime?> Deleted { get; set; } = new OptionalField<DateTime?>();
    public string? Notes { get; set; } = null;
    public IEnumerable<string>? AddTags { get; set; } = null;
    public IEnumerable<string>? RemoveTags { get; set; } = null;

    public TransactionUpdateRequest(Transaction transaction)
        : this()
    {
        ID = transaction.ID;
        Amount = transaction.Amount;
        Date = transaction.Date;
        Category = new OptionalField<string?>(transaction.Category);
        Subcategory = new OptionalField<string?>(transaction.Subcategory);
        MerchantName = new OptionalField<string?>(transaction.MerchantName);
        Deleted = new OptionalField<DateTime?>(transaction.Deleted);
        Notes = transaction.Notes;
        AddTags = null;
        RemoveTags = null;
    }
}
