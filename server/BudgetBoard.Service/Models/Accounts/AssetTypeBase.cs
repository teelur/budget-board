using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

public class AssetTypeBase : IAssetType
{
    public string Value { get; set; }
    public string Parent { get; set; }

    [JsonConstructor]
    public AssetTypeBase()
    {
        Value = string.Empty;
        Parent = string.Empty;
    }
}
