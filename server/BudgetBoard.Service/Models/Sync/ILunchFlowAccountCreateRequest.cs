namespace BudgetBoard.Service.Models;

public interface ILunchFlowAccountCreateRequest
{
    string Name { get; }
    string SyncID { get; }
    string InstitutionName { get; }
    string InstitutionLogo { get; }
    string Provider { get; }
    string? Currency { get; }
    string? Status { get; }
    decimal Balance { get; }
    int BalanceDate { get; }
    DateTime? LastSync { get; }
    Guid? LinkedAccountId { get; }
}
