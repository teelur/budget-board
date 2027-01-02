namespace BudgetBoard.Service.Models;

public interface ILunchFlowAccountUpdateRequest
{
    Guid ID { get; }
    string Name { get; }
    string InstitutionName { get; }
    string InstitutionLogo { get; }
    string Provider { get; }
    string? Currency { get; }
    string? Status { get; }
    decimal Balance { get; }
    DateTime BalanceDate { get; }
    DateTime? LastSync { get; }
}
