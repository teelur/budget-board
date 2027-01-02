namespace BudgetBoard.Service.Models;

public interface IValueResponse
{
    Guid ID { get; }
    decimal Amount { get; }
    DateOnly Date { get; }
    Guid AssetID { get; }
}
