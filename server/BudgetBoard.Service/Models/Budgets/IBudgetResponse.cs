namespace BudgetBoard.Service.Models;

public interface IBudgetResponse
{
    Guid ID { get; }
    DateOnly Month { get; }
    string Category { get; }
    decimal Limit { get; }
    DateOnly? RolloverStartMonth { get; }
    decimal Rollover { get; }
    bool AutoUpdateLimit { get; }
    Guid UserID { get; }
}
