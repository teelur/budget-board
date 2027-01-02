namespace BudgetBoard.Service.Models;

public class BudgetCreateRequest : IBudgetCreateRequest
{
    public DateOnly Month { get; set; } = DateOnly.MinValue;
    public string Category { get; set; } = string.Empty;
    public decimal Limit { get; set; } = 0;
    public DateOnly? RolloverStartMonth { get; set; } = null;
}
