namespace BudgetBoard.Service.Models;

public interface ISimpleFinAccountsData
{
    IEnumerable<string> Errors { get; }
    IEnumerable<ISimpleFinAccountData> Accounts { get; }
}
