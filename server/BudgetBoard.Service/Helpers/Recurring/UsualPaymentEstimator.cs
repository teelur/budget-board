using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Helpers;

/// <summary>
/// Works out what has typically been paid on a debt, or put into savings, from an account's
/// recorded transactions.
/// </summary>
public static class UsualPaymentEstimator
{
    private const int MonthsOfHistory = 3;

    /// <summary>
    /// Averages the last three complete months. Payments are the money coming into the account,
    /// less anything spent from it: the net amount plus a month's interest, but never more than
    /// what came in, which covers accounts that do not record interest.
    /// </summary>
    /// <returns>The monthly payment, or null if there is no usable history.</returns>
    public static decimal? EstimateDebtPayment(Account account, decimal balance, DateOnly today)
    {
        var history = GetRecentHistory(account, today);
        if (history == null)
            return null;

        var (transactions, months) = history.Value;
        var paidIn = transactions.Where(t => t.Amount > 0).Sum(t => t.Amount) / months;
        var net = transactions.Sum(t => t.Amount) / months;
        var payment = Math.Min(paidIn, net + balance * account.InterestRate / 12);

        return payment > 0 ? Math.Round(payment, 2) : null;
    }

    /// <summary>
    /// Averages the net amount of the last three complete months, less a month's interest, which
    /// the forecast adds by itself.
    /// </summary>
    /// <returns>
    /// The monthly contribution, which is negative if the account has been drawn down, or null if
    /// there is no history.
    /// </returns>
    public static decimal? EstimateContribution(Account account, decimal balance, DateOnly today)
    {
        var history = GetRecentHistory(account, today);
        if (history == null)
            return null;

        var (transactions, months) = history.Value;
        var net = transactions.Sum(t => t.Amount) / months;
        var interest = Math.Max(balance, 0) * account.InterestRate / 12;

        // Interest is only taken off money coming in, so withdrawals are not overstated.
        return Math.Round(net > 0 ? Math.Max(net - interest, 0) : net, 2);
    }

    /// <summary>
    /// Averages amounts over the last three complete months.
    /// </summary>
    /// <returns>The monthly average, or null if there is no complete month of history.</returns>
    public static decimal? AverageRecentMonths(
        IReadOnlyCollection<(DateOnly Date, decimal Amount)> amounts,
        DateOnly today
    )
    {
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        if (!amounts.Any(a => a.Date < thisMonth))
            return null;

        var (start, months) = GetRecentPeriod(amounts.Min(a => a.Date), thisMonth);

        return Math.Round(
            amounts.Where(a => a.Date >= start && a.Date < thisMonth).Sum(a => a.Amount) / months,
            2
        );
    }

    /// <returns>
    /// The transactions of the recent complete months and how many months they cover, or null if
    /// the account has no complete month of history.
    /// </returns>
    private static (List<Transaction> Transactions, int Months)? GetRecentHistory(
        Account account,
        DateOnly today
    )
    {
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var transactions = account
            .Transactions.NotDeleted()
            .Where(t => t.Date < thisMonth)
            .ToList();
        if (transactions.Count == 0)
            return null;

        var (start, months) = GetRecentPeriod(transactions.Min(t => t.Date), thisMonth);

        return (transactions.Where(t => t.Date >= start).ToList(), months);
    }

    /// <returns>The first month that counts as recent, and how many complete months follow.</returns>
    private static (DateOnly Start, int Months) GetRecentPeriod(
        DateOnly earliest,
        DateOnly thisMonth
    )
    {
        var start = thisMonth.AddMonths(-MonthsOfHistory);
        var earliestMonth = new DateOnly(earliest.Year, earliest.Month, 1);
        if (earliestMonth > start)
            start = earliestMonth;

        var months = (thisMonth.Year - start.Year) * 12 + thisMonth.Month - start.Month;

        return (start, months);
    }
}
