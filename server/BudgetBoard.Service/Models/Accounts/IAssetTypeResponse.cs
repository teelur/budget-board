namespace BudgetBoard.Service.Models;

public interface IAssetTypeResponse
{
    Guid ID { get; }
    string Value { get; }
    string Parent { get; }
}
