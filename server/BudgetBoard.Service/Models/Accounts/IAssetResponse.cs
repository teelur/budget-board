namespace BudgetBoard.Service.Models;

public interface IAssetResponse
{
    Guid ID { get; }
    string Name { get; }
    decimal? CurrentValue { get; }
    DateOnly? ValueDate { get; }
    DateOnly? PurchaseDate { get; }
    decimal? PurchasePrice { get; }
    DateOnly? SellDate { get; }
    decimal? SellPrice { get; }
    bool Hide { get; }
    DateTime? Deleted { get; }
    string? Type { get; }
    int Index { get; }
    Guid UserID { get; }
}
