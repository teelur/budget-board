namespace BudgetBoard.Service.Models;

public class AssetTypeUpdateRequest() : IAssetTypeUpdateRequest
{
    public Guid ID { get; set; } = Guid.Empty;
    public string? Value { get; set; }
    public string? Parent { get; set; }
}
