using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class AssetResponse() : IAssetResponse
{
    public Guid ID { get; set; } = Guid.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal? CurrentValue { get; set; } = null;
    public DateOnly? ValueDate { get; set; } = null;
    public DateOnly? PurchaseDate { get; set; } = null;
    public decimal? PurchasePrice { get; set; } = null;
    public DateOnly? SellDate { get; set; } = null;
    public decimal? SellPrice { get; set; } = null;
    public bool Hide { get; set; } = false;
    public DateTime? Deleted { get; set; } = null;
    public string? Type { get; set; } = null;
    public int Index { get; set; } = 0;
    public Guid UserID { get; set; } = Guid.Empty;

    public AssetResponse(Asset asset)
        : this()
    {
        ID = asset.ID;
        Name = asset.Name;
        CurrentValue = asset.Values.OrderByDescending(v => v.Date).FirstOrDefault()?.Amount;
        ValueDate = asset.Values.OrderByDescending(v => v.Date).FirstOrDefault()?.Date;
        PurchaseDate = asset.PurchaseDate;
        PurchasePrice = asset.PurchasePrice;
        SellDate = asset.SellDate;
        SellPrice = asset.SellPrice;
        Hide = asset.Hide;
        Deleted = asset.Deleted;
        Type = asset.Type;
        Index = asset.Index;
        UserID = asset.UserID;
    }
}
