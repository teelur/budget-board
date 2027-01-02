using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class SimpleFinAccountResponse(SimpleFinAccount simpleFinAccount) : ISimpleFinAccountResponse
{
    public Guid ID { get; init; } = simpleFinAccount.ID;
    public string SyncID { get; init; } = simpleFinAccount.SyncID;
    public string Name { get; init; } = simpleFinAccount.Name;
    public string Currency { get; init; } = simpleFinAccount.Currency;
    public decimal Balance { get; init; } = simpleFinAccount.Balance;
    public DateTime BalanceDate { get; init; } =
        DateTimeOffset.FromUnixTimeSeconds(simpleFinAccount.BalanceDate).UtcDateTime;
    public DateTime? LastSync { get; init; } = simpleFinAccount.LastSync;
    public DateOnly? SyncStartDate { get; init; } = simpleFinAccount.SyncStartDate;
    public Guid? OrganizationId { get; init; } = simpleFinAccount.OrganizationId;
    public Guid? LinkedAccountId { get; init; } = simpleFinAccount.LinkedAccountId;
}
