namespace BudgetBoard.Service.Models;

public class AssetUpdateRequest() : IAssetUpdateRequest
{
    public Guid ID { get; set; } = Guid.Empty;
    public OptionalField<string> Name { get; set; }
    public OptionalField<DateOnly?> PurchaseDate { get; set; }
    public OptionalField<decimal?> PurchasePrice { get; set; }
    public OptionalField<DateOnly?> SellDate { get; set; }
    public OptionalField<decimal?> SellPrice { get; set; }
    public OptionalField<bool> Hide { get; set; }
    public OptionalField<string> Type { get; set; }
}
