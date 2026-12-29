using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Helpers;

/// <param name="Amount">The expected amount, with the sign of the payments.</param>
/// <param name="Smallest">The end of the likely range closest to zero.</param>
/// <param name="Largest">The end of the likely range furthest from zero.</param>
/// <param name="IsRangeFromHistory">Whether the range comes from real payments, not a rough guess.</param>
internal sealed record RecurringAmountEstimate(
    decimal Amount,
    decimal Smallest,
    decimal Largest,
    bool IsRangeFromHistory
);

/// <summary>
/// Estimates what a recurring rule's next payment will be from the payments already linked to it.
/// </summary>
internal static class RecurringAmountEstimator
{
    private const int MinimumPayments = 2;
    private const int RecentPayments = 6;
    private const int RecentInfrequentPayments = 3;
    private const int MinimumRangePayments = 3;
    private const decimal DefaultRange = 0.5M;

    // Rules that repeat less often than this have too few payments a year to show a season.
    private const double MaximumSeasonalGapDays = 45;
    private const int SeasonDays = 45;
    private const int MinimumSeasonPayments = 2;

    // How recent payments compare with a year earlier, such as after a price increase.
    private const int TrendDays = 100;
    private const int TrendMatchDays = 16;
    private const int MinimumTrendPayments = 3;
    private const decimal MinimumTrend = 0.5M;
    private const decimal MaximumTrend = 2;

    /// <param name="gapDays">Roughly how many days there are between due dates.</param>
    public static RecurringAmountEstimate Estimate(
        RecurringRule rule,
        DateOnly dueDate,
        double gapDays
    )
    {
        if (rule.AmountMode == RecurringAmountMode.Fixed)
        {
            return new RecurringAmountEstimate(rule.Amount, rule.Amount, rule.Amount, false);
        }

        var payments = GetPayments(rule);
        if (payments.Count < MinimumPayments)
        {
            // One payment says less than the amount the user entered.
            return CreateEstimate([rule.Amount]);
        }

        if (gapDays > MaximumSeasonalGapDays)
        {
            return CreateEstimate(GetLatestAmounts(payments, RecentInfrequentPayments));
        }

        return CreateEstimate(
            GetSeasonalAmounts(payments, dueDate) ?? GetLatestAmounts(payments, RecentPayments)
        );
    }

    /// <summary>
    /// Gets the latest payment when it differs from the amount of a rule that expects the same
    /// amount each time.
    /// </summary>
    public static decimal? GetChangedAmount(RecurringRule rule)
    {
        if (rule.AmountMode != RecurringAmountMode.Fixed)
        {
            return null;
        }

        var latest = GetPayments(rule).LastOrDefault();
        return latest is null || latest.Amount == rule.Amount ? null : latest.Amount;
    }

    /// <summary>
    /// Gets the payments a year before the due date, adjusted for how payments have changed since.
    /// </summary>
    private static List<decimal>? GetSeasonalAmounts(
        IReadOnlyList<Transaction> payments,
        DateOnly dueDate
    )
    {
        var lastYear = dueDate.AddYears(-1);
        if (payments[0].Date > lastYear)
        {
            return null;
        }

        var season = payments
            .Where(payment => GetDaysApart(payment.Date, lastYear) <= SeasonDays)
            .Select(payment => payment.Amount)
            .ToList();
        if (season.Count < MinimumSeasonPayments)
        {
            return null;
        }

        var trend = GetTrend(payments);
        return [.. season.Select(amount => amount * trend)];
    }

    private static decimal GetTrend(IReadOnlyList<Transaction> payments)
    {
        var latestDate = payments[^1].Date;
        var changes = new List<decimal>();
        foreach (
            var payment in payments.Where(payment =>
                GetDaysApart(payment.Date, latestDate) <= TrendDays
            )
        )
        {
            var lastYear = payment.Date.AddYears(-1);
            var previous = payments
                .Where(other => GetDaysApart(other.Date, lastYear) <= TrendMatchDays)
                .MinBy(other => GetDaysApart(other.Date, lastYear));
            if (previous is not null)
            {
                changes.Add(payment.Amount / previous.Amount);
            }
        }

        return changes.Count < MinimumTrendPayments
            ? 1
            : Math.Clamp(GetMedian(changes), MinimumTrend, MaximumTrend);
    }

    /// <summary>
    /// Gets a rule's payments, oldest first. Refunds are left out.
    /// </summary>
    private static List<Transaction> GetPayments(RecurringRule rule)
    {
        var transactions = rule
            .Transactions.Where(transaction =>
                transaction.Deleted is null && transaction.Amount != 0
            )
            .OrderBy(transaction => transaction.Date)
            .ToList();
        // Refunds are the less common direction. The saved amount decides when they are equal.
        var balance = transactions.Sum(transaction => Math.Sign(transaction.Amount));
        var direction = balance == 0 ? Math.Sign(rule.Amount) : Math.Sign(balance);
        return [.. transactions.Where(payment => Math.Sign(payment.Amount) == direction)];
    }

    private static List<decimal> GetLatestAmounts(IReadOnlyList<Transaction> payments, int count) =>
        [.. payments.TakeLast(count).Select(payment => payment.Amount)];

    private static RecurringAmountEstimate CreateEstimate(IReadOnlyCollection<decimal> amounts)
    {
        var estimate = GetMedian(amounts);
        if (amounts.Count < MinimumRangePayments)
        {
            return new RecurringAmountEstimate(
                Round(estimate),
                Round(estimate * (1 - DefaultRange)),
                Round(estimate * (1 + DefaultRange)),
                false
            );
        }

        return new RecurringAmountEstimate(
            Round(estimate),
            Round(amounts.MinBy(Math.Abs)),
            Round(amounts.MaxBy(Math.Abs)),
            true
        );
    }

    private static decimal GetMedian(IEnumerable<decimal> amounts)
    {
        var sorted = amounts.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 0 ? (sorted[middle - 1] + sorted[middle]) / 2 : sorted[middle];
    }

    private static int GetDaysApart(DateOnly first, DateOnly second) =>
        Math.Abs(first.DayNumber - second.DayNumber);

    private static decimal Round(decimal amount) =>
        Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
