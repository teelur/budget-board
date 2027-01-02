namespace BudgetBoard.Service.Models;

public class SimpleFinAccountCreateRequest : ISimpleFinAccountCreateRequest
{
    public string SyncID { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Currency { get; init; } = string.Empty;
    public decimal Balance { get; init; } = 0;
    public int BalanceDate { get; init; } = 0;
    public Guid OrganizationId { get; init; } = Guid.Empty;
}
