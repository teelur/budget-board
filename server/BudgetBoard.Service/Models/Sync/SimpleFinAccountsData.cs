namespace BudgetBoard.Service.Models;

public class SimpleFinAccountsData : ISimpleFinAccountsData
{
    public IEnumerable<string> Errors { get; init; } = [];
    public IEnumerable<SimpleFinAccountData> Accounts { get; init; } = [];
    IEnumerable<ISimpleFinAccountData> ISimpleFinAccountsData.Accounts => Accounts;
}
