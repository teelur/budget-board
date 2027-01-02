namespace BudgetBoard.Service.Models;

public interface IAssetUpdateRequest
{
    Guid ID { get; }
    OptionalField<string> Name { get; }
    OptionalField<DateOnly?> PurchaseDate { get; }
    OptionalField<decimal?> PurchasePrice { get; }
    OptionalField<DateOnly?> SellDate { get; }
    OptionalField<decimal?> SellPrice { get; }
    OptionalField<bool> Hide { get; }
    OptionalField<string> Type { get; }
}
