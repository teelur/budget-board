using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Helpers;

/// <summary>
/// Works out what has typically been paid on a debt account from its recorded transactions.
/// </summary>
public static class UsualDebtPaymentEstimator
{
    private const int MonthsOfHistory = 3;

    /// <summary>
    /// Averages the last three complete months. Payments are the money coming into the account,
    /// less anything spent from it: the net amount plus a month's interest, but never more than
    /// what came in, which covers accounts that do not record interest.
    /// </summary>
    /// <returns>The monthly payment, or null if there is no usable history.</returns>
    public static decimal? Estimate(Account account, decimal balance, DateOnly today)
    {
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var transactions = account
            .Transactions.Where(t => t.Deleted == null && t.Date < thisMonth)
            .ToList();
        if (transactions.Count == 0)
            return null;

        var earliest = transactions.Min(t => t.Date);
        var start = thisMonth.AddMonths(-MonthsOfHistory);
        var earliestMonth = new DateOnly(earliest.Year, earliest.Month, 1);
        if (earliestMonth > start)
            start = earliestMonth;

        var months = (thisMonth.Year - start.Year) * 12 + thisMonth.Month - start.Month;
        var recent = transactions.Where(t => t.Date >= start).ToList();

        var paidIn = recent.Where(t => t.Amount > 0).Sum(t => t.Amount) / months;
        var net = recent.Sum(t => t.Amount) / months;
        var payment = Math.Min(paidIn, net + balance * account.InterestRate / 12);

        return payment > 0 ? Math.Round(payment, 2) : null;
    }
}
