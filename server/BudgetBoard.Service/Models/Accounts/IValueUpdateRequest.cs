namespace BudgetBoard.Service.Models;

public interface IValueUpdateRequest
{
    Guid ID { get; }
    decimal? Amount { get; }
    DateOnly? Date { get; }
}
