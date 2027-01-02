namespace BudgetBoard.Service.Models;

public interface IBalanceUpdateRequest
{
    Guid ID { get; }
    decimal? Amount { get; }
    DateOnly? Date { get; }
}
