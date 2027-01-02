namespace BudgetBoard.Service.Models;

public class LunchFlowAccountUpdateRequest : ILunchFlowAccountUpdateRequest
{
    public Guid ID { get; init; }
    public string Name { get; init; } = string.Empty;
    public string InstitutionName { get; init; } = string.Empty;
    public string InstitutionLogo { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string? Currency { get; init; } = string.Empty;
    public string? Status { get; init; } = string.Empty;
    public decimal Balance { get; init; } = 0;
    public DateTime BalanceDate { get; init; } = DateTime.UnixEpoch;
    public DateTime? LastSync { get; init; } = null;
}
