namespace BudgetBoard.Service.Models;

public class SimpleFinAccountUpdateRequest : ISimpleFinAccountUpdateRequest
{
    public Guid ID { get; init; }
    public string SyncID { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Currency { get; init; } = string.Empty;
    public decimal Balance { get; init; } = 0.0M;
    public DateTime BalanceDate { get; init; } = DateTime.UtcNow;
    public DateTime? LastSync { get; init; } = null;
    public Guid? OrganizationId { get; init; } = null;
    public Guid? LinkedAccountId { get; init; } = null;
}
