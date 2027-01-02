namespace BudgetBoard.Service.Models;

public interface IBalanceCreateRequest
{
    decimal Amount { get; }
    DateOnly Date { get; }
    Guid AccountID { get; }
}
