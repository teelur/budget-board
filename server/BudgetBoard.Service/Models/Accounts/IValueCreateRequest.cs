namespace BudgetBoard.Service.Models;

public interface IValueCreateRequest
{
    decimal Amount { get; }
    DateOnly Date { get; }
    Guid AssetID { get; }
}
