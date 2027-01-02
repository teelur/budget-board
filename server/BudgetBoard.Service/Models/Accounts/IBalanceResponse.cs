namespace BudgetBoard.Service.Models;

public interface IBalanceResponse
{
    Guid ID { get; }
    decimal Amount { get; }
    DateOnly Date { get; }
    Guid AccountID { get; }
}
