namespace BudgetBoard.Service.Models;

public class AssetTypeCreateRequest : IAssetTypeCreateRequest
{
    public string Value { get; set; } = string.Empty;
    public string Parent { get; set; } = string.Empty;
}
