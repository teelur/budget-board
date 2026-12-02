using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Helpers;

public static class AccountBalanceHelpers
{
    public static Balance? GetLatestBalanceOnOrBefore(Account account, DateOnly date)
    {
        return account.Balances.Where(balance => balance.Date <= date)
            .OrderByDescending(balance => balance.Date)
            .FirstOrDefault();
    }
}
