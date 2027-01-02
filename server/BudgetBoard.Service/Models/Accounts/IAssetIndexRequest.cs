namespace BudgetBoard.Service.Models;

public interface IAssetIndexRequest
{
    Guid ID { get; }
    int Index { get; }
}
