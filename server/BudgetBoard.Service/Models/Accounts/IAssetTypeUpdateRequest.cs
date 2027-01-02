namespace BudgetBoard.Service.Models;

public interface IAssetTypeUpdateRequest
{
    Guid ID { get; }
    string? Value { get; }
    string? Parent { get; }
}
