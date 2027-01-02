namespace BudgetBoard.Service.Models;

public class ValueUpdateRequest() : IValueUpdateRequest
{
    public Guid ID { get; set; } = Guid.Empty;
    public decimal? Amount { get; set; } = null;
    public DateOnly? Date { get; set; } = null;
}
