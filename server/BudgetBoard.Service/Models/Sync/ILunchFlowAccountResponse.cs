namespace BudgetBoard.Service.Models;

public interface ILunchFlowAccountResponse
{
    Guid ID { get; }
    string Name { get; }
    string SyncID { get; }
    string InstitutionName { get; }
    string InstitutionLogo { get; }
    string Provider { get; }
    string Currency { get; }
    string Status { get; }
    decimal Balance { get; }
    DateTime BalanceDate { get; }
    DateTime? LastSync { get; }
    DateOnly? SyncStartDate { get; }
    Guid? LinkedAccountId { get; }
}
