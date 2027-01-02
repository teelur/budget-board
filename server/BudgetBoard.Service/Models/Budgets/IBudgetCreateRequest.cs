namespace BudgetBoard.Service.Models;

public interface IBudgetCreateRequest
{
    DateOnly Month { get; }
    string Category { get; }
    decimal Limit { get; }
    DateOnly? RolloverStartMonth { get; }
}
