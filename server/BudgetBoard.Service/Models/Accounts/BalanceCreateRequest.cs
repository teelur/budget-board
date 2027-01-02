using System.Text.Json.Serialization;

namespace BudgetBoard.Service.Models;

[method: JsonConstructor]
public class BalanceCreateRequest() : IBalanceCreateRequest
{
    public decimal Amount { get; set; } = 0;
    public DateOnly Date { get; set; } = DateOnly.MinValue;
    public Guid AccountID { get; set; } = Guid.NewGuid();
}
