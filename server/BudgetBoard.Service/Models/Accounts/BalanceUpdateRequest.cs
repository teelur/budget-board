using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

[method: JsonConstructor]
public class BalanceUpdateRequest() : IBalanceUpdateRequest
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public decimal? Amount { get; set; } = null;
    public DateOnly? Date { get; set; } = null;
}
