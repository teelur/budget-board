using System.Data;
using BudgetBoard.Database.Models;

namespace BudgetBoard.Service;

public partial class TransactionService
{
    private static void SubtractAmountFromBalances(
        Transaction transaction,
        decimal amount,
        DateOnly date
    )
    {
        var balancesAfterDate = transaction.Account!.Balances.Where(b => b.Date >= date);
        balancesAfterDate.ToList().ForEach(balance => balance.Amount -= amount);
    }

    private static void AddAmountToBalances(Transaction transaction, decimal amount, DateOnly date)
    {
        var balancesAfterDate = transaction.Account!.Balances.Where(b => b.Date >= date);
        balancesAfterDate.ToList().ForEach(balance => balance.Amount += amount);
    }

    private void CreateBalanceForDateIfNotExists(Account account, DateOnly date)
    {
        var existingBalance = account.Balances.FirstOrDefault(b => b.Date == date);
        if (existingBalance == null)
        {
            var precedingBalance = account
                .Balances.Where(b => b.Date < date)
                .OrderByDescending(b => b.Date)
                .FirstOrDefault();

            var newBalance = new Balance
            {
                Amount = precedingBalance?.Amount ?? 0,
                Date = date,
                AccountID = account.ID,
            };

            userDataContext.Balances.Add(newBalance);
        }
    }
}
