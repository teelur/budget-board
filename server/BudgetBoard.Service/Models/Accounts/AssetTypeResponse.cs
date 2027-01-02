using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class AssetTypeResponse : IAssetTypeResponse
{
    public Guid ID { get; set; }
    public string Value { get; set; }
    public string Parent { get; set; }

    public AssetTypeResponse(AssetType assetType)
    {
        ID = assetType.ID;
        Value = assetType.Value;
        Parent = assetType.Parent;
    }

    public AssetTypeResponse(IAssetType assetType)
    {
        ID = Guid.Empty;
        Value = assetType.Value;
        Parent = assetType.Parent;
    }
}
