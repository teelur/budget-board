namespace BudgetBoard.Service.Models;

public class ValueCreateRequest() : IValueCreateRequest
{
    public decimal Amount { get; set; } = 0;
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    public Guid AssetID { get; set; } = Guid.Empty;
}
