namespace BudgetBoard.Service.Helpers;

public enum DebtPayoffStrategy
{
    /// <summary>
    /// Smallest balance first.
    /// </summary>
    Snowball,

    /// <summary>
    /// Highest interest rate first.
    /// </summary>
    Avalanche,
}

public enum DebtPayoffStatus
{
    PaidOff,

    /// <summary>
    /// The monthly payment cannot clear the debts within <see cref="DebtPayoffCalculator.MaxMonths"/>.
    /// </summary>
    NeverPaidOff,
}

/// <param name="ID">Identifier of the debt.</param>
/// <param name="Balance">Amount owed, as a positive number.</param>
/// <param name="AnnualInterestRate">APR as a fraction, so 0.2 is 20%.</param>
/// <param name="UsualPayment">What has typically been paid each month; null if unknown.</param>
public record DebtPayoffInput(
    Guid ID,
    decimal Balance,
    decimal AnnualInterestRate,
    decimal? UsualPayment = null
);

public record DebtPayoffPayment(Guid ID, decimal Payment, decimal Interest, decimal Balance);

/// <param name="Number">Months from now, starting at 1.</param>
public record DebtPayoffMonth(int Number, IReadOnlyList<DebtPayoffPayment> Payments);

/// <param name="PayoffMonth">Month in which the debt reaches zero.</param>
public record DebtPayoffSummary(Guid ID, int PayoffMonth, decimal TotalInterest);

/// <param name="Status">Whether the debts get paid off. The lists are empty unless they do.</param>
/// <param name="Debts">Debts in the order the strategy targets them.</param>
public record DebtPayoffResult(
    DebtPayoffStatus Status,
    IReadOnlyList<DebtPayoffSummary> Debts,
    IReadOnlyList<DebtPayoffMonth> Schedule
)
{
    public int Months => Schedule.Count;

    public decimal TotalInterest => Debts.Sum(d => d.TotalInterest);
}

/// <summary>
/// Simulates paying off several debts with one fixed monthly payment.
/// </summary>
public static class DebtPayoffCalculator
{
    public const int MaxMonths = 1200;

    /// <summary>
    /// Each month interest accrues. Every debt except the target gets what has usually been paid
    /// on it, or just its interest if that is unknown, and the target gets the rest. The total
    /// paid stays the same, so the payment of a paid off debt rolls over to the next one.
    /// </summary>
    public static DebtPayoffResult Calculate(
        IReadOnlyList<DebtPayoffInput> debts,
        decimal monthlyPayment,
        DebtPayoffStrategy strategy
    )
    {
        var ordered = Order(debts.Where(d => d.Balance > 0), strategy);
        var balances = ordered.Select(d => d.Balance).ToArray();
        var startingTotal = balances.Sum();

        var payoffMonths = new int[ordered.Count];
        var totalInterest = new decimal[ordered.Count];
        var schedule = new List<DebtPayoffMonth>();

        while (balances.Any(b => b > 0))
        {
            // A runaway balance would eventually overflow, so give up early.
            if (schedule.Count == MaxMonths || balances.Sum() > startingTotal * 10)
            {
                return new DebtPayoffResult(DebtPayoffStatus.NeverPaidOff, [], []);
            }

            var interest = new decimal[ordered.Count];
            for (var i = 0; i < ordered.Count; i++)
            {
                interest[i] = MonthlyInterest(balances[i], ordered[i].AnnualInterestRate);
                balances[i] += interest[i];
                totalInterest[i] += interest[i];
            }

            var payments = Allocate(ordered, balances, interest, monthlyPayment);

            var month = schedule.Count + 1;
            var monthPayments = new List<DebtPayoffPayment>();
            for (var i = 0; i < ordered.Count; i++)
            {
                if (payoffMonths[i] != 0)
                    continue;

                balances[i] -= payments[i];
                if (balances[i] == 0)
                    payoffMonths[i] = month;

                monthPayments.Add(
                    new DebtPayoffPayment(ordered[i].ID, payments[i], interest[i], balances[i])
                );
            }
            schedule.Add(new DebtPayoffMonth(month, monthPayments));
        }

        var summaries = ordered
            .Select((d, i) => new DebtPayoffSummary(d.ID, payoffMonths[i], totalInterest[i]))
            .ToList();

        return new DebtPayoffResult(DebtPayoffStatus.PaidOff, summaries, schedule);
    }

    /// <summary>
    /// Finds the smallest monthly payment, to the cent, that pays off the debts in time.
    /// </summary>
    /// <returns>The payment, or null if there are no months to pay in.</returns>
    public static decimal? CalculateRequiredMonthlyPayment(
        IReadOnlyList<DebtPayoffInput> debts,
        int months,
        DebtPayoffStrategy strategy
    )
    {
        if (months <= 0)
            return null;

        months = Math.Min(months, MaxMonths);

        bool PaysOffInTime(long cents)
        {
            var result = Calculate(debts, cents / 100M, strategy);
            return result.Status == DebtPayoffStatus.PaidOff && result.Months <= months;
        }

        // Paying every balance plus a month of interest at once always clears the debts.
        var low = 0L;
        var high = (long)
            Math.Ceiling(
                debts
                    .Where(d => d.Balance > 0)
                    .Sum(d => d.Balance + MonthlyInterest(d.Balance, d.AnnualInterestRate)) * 100
            );

        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (PaysOffInTime(middle))
                high = middle;
            else
                low = middle + 1;
        }

        return high / 100M;
    }

    /// <summary>
    /// Sorts debts into the order the strategy targets them.
    /// </summary>
    public static List<DebtPayoffInput> Order(
        IEnumerable<DebtPayoffInput> debts,
        DebtPayoffStrategy strategy
    ) =>
        strategy == DebtPayoffStrategy.Snowball
            ? [.. debts.OrderBy(d => d.Balance).ThenByDescending(d => d.AnnualInterestRate)]
            : [.. debts.OrderByDescending(d => d.AnnualInterestRate).ThenBy(d => d.Balance)];

    private static decimal[] Allocate(
        List<DebtPayoffInput> ordered,
        decimal[] balances,
        decimal[] interest,
        decimal monthlyPayment
    )
    {
        var payments = new decimal[ordered.Count];
        var target = Array.FindIndex(balances, b => b > 0);
        var others = Enumerable
            .Range(0, ordered.Count)
            .Where(i => i != target && balances[i] > 0)
            .ToList();

        var wanted = new decimal[ordered.Count];
        var floors = new decimal[ordered.Count];
        foreach (var i in others)
        {
            wanted[i] = Math.Min(ordered[i].UsualPayment ?? interest[i], balances[i]);
            floors[i] = Math.Min(wanted[i], interest[i]);
        }

        // Paying less than usual shrinks the other payments towards their interest, so that the
        // target's interest stays covered.
        var available = monthlyPayment - interest[target];
        var totalWanted = others.Sum(i => wanted[i]);
        var totalFloors = others.Sum(i => floors[i]);
        var scale = 1M;
        if (totalWanted > available && totalWanted > totalFloors)
        {
            scale = Math.Max(0, (available - totalFloors) / (totalWanted - totalFloors));
        }

        var remaining = monthlyPayment;
        foreach (var i in others)
        {
            var share = floors[i] + (wanted[i] - floors[i]) * scale;
            payments[i] = Math.Min(Math.Floor(share * 100) / 100, remaining);
            remaining -= payments[i];
        }

        // The target takes what is left, then anything it does not need moves down the order.
        foreach (var i in others.Prepend(target))
        {
            var extra = Math.Min(balances[i] - payments[i], remaining);
            payments[i] += extra;
            remaining -= extra;
        }

        return payments;
    }

    private static decimal MonthlyInterest(decimal balance, decimal annualInterestRate) =>
        RoundToCents(balance * annualInterestRate / 12);

    private static decimal RoundToCents(decimal amount) =>
        Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
