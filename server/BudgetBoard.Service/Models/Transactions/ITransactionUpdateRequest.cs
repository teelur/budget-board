namespace BudgetBoard.Service.Models;

public interface ITransactionUpdateRequest
{
    Guid ID { get; }
    decimal? Amount { get; }
    DateOnly? Date { get; }
    OptionalField<string?> Category { get; }
    OptionalField<string?> Subcategory { get; }
    OptionalField<string?> MerchantName { get; }
    OptionalField<DateTime?> Deleted { get; }
    string? Notes { get; }
    IEnumerable<string>? AddTags { get; }
    IEnumerable<string>? RemoveTags { get; }
}
