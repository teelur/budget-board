namespace BudgetBoard.Service.Models;

public interface ISimpleFinAccountCreateRequest
{
    string SyncID { get; }
    string Name { get; }
    string Currency { get; }
    decimal Balance { get; }
    int BalanceDate { get; }
    Guid OrganizationId { get; }
}
