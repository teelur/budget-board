using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class LunchFlowAccountResponse(LunchFlowAccount lunchFlowAccount) : ILunchFlowAccountResponse
{
    public Guid ID { get; init; } = lunchFlowAccount.ID;
    public string Name { get; init; } = lunchFlowAccount.Name;
    public string SyncID { get; init; } = lunchFlowAccount.SyncID;
    public string InstitutionName { get; init; } = lunchFlowAccount.InstitutionName;
    public string InstitutionLogo { get; init; } = lunchFlowAccount.InstitutionLogo;
    public string Provider { get; init; } = lunchFlowAccount.Provider;
    public string Currency { get; init; } = lunchFlowAccount.Currency;
    public string Status { get; init; } = lunchFlowAccount.Status;
    public decimal Balance { get; init; } = lunchFlowAccount.Balance;
    public DateTime BalanceDate { get; init; } =
        DateTimeOffset.FromUnixTimeSeconds(lunchFlowAccount.BalanceDate).UtcDateTime;
    public DateTime? LastSync { get; init; } = lunchFlowAccount.LastSync;
    public DateOnly? SyncStartDate { get; init; } = lunchFlowAccount.SyncStartDate;
    public Guid? LinkedAccountId { get; init; } = lunchFlowAccount.LinkedAccountId;
}
