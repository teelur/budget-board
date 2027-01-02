namespace BudgetBoard.Service.Models;

public class LunchFlowAccountCreateRequest : ILunchFlowAccountCreateRequest
{
    public string Name { get; init; } = string.Empty;
    public string SyncID { get; init; } = string.Empty;
    public string InstitutionName { get; init; } = string.Empty;
    public string InstitutionLogo { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string? Currency { get; init; } = string.Empty;
    public string? Status { get; init; } = string.Empty;
    public decimal Balance { get; init; } = 0;
    public int BalanceDate { get; init; } = (int)DateTimeOffset.UnixEpoch.ToUnixTimeSeconds();
    public DateTime? LastSync { get; init; } = null;
    public Guid? LinkedAccountId { get; init; } = null;
}
