namespace BudgetBoard.Service.Models;

public interface ISimpleFinAccountData
{
    ISimpleFinOrganizationData Org { get; }
    string Id { get; }
    string Name { get; }
    string Currency { get; }
    string Balance { get; }
    string? AvailableBalance { get; }
    int BalanceDate { get; }
    IEnumerable<ISimpleFinTransactionData> Transactions { get; }
}
