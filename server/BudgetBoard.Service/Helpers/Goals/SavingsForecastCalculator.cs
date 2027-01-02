namespace BudgetBoard.Service.Helpers;

/// <param name="Reached">
/// Whether the target is reached within <see cref="DebtPayoffCalculator.MaxMonths"/>.
/// </param>
/// <param name="Balances">
/// Balance at the end of each month. Empty unless the target is reached.
/// </param>
public record SavingsForecastResult(
    bool Reached,
    IReadOnlyList<decimal> Balances,
    decimal TotalInterest
)
{
    public int Months => Balances.Count;
}

/// <summary>
/// Simulates saving towards a target with a fixed monthly contribution.
/// </summary>
public static class SavingsForecastCalculator
{
    /// <summary>
    /// Each month interest is earned on the balance, then the contribution is added.
    /// </summary>
    public static SavingsForecastResult Calculate(
        decimal balance,
        decimal target,
        decimal annualInterestRate,
        decimal monthlyContribution
    )
    {
        var balances = new List<decimal>();
        var totalInterest = 0M;

        while (balance < target)
        {
            var interest = Math.Round(
                Math.Max(balance, 0) * annualInterestRate / 12,
                2,
                MidpointRounding.AwayFromZero
            );
            if (
                balances.Count == DebtPayoffCalculator.MaxMonths
                || interest + monthlyContribution <= 0
            )
            {
                return new SavingsForecastResult(false, [], 0);
            }

            balance += interest + monthlyContribution;
            totalInterest += interest;
            balances.Add(balance);
        }

        return new SavingsForecastResult(true, balances, totalInterest);
    }

    /// <summary>
    /// Finds the smallest monthly contribution, to the cent, that reaches the target in time.
    /// </summary>
    public static decimal CalculateRequiredMonthlyContribution(
        decimal balance,
        decimal target,
        decimal annualInterestRate,
        int months
    )
    {
        // Contributing the whole shortfall every month always gets there.
        var low = 0L;
        var high = (long)Math.Ceiling(Math.Max(target - balance, 0) * 100);

        while (low < high)
        {
            var middle = low + (high - low) / 2;
            var result = Calculate(balance, target, annualInterestRate, middle / 100M);
            if (result.Reached && result.Months <= months)
                high = middle;
            else
                low = middle + 1;
        }

        return high / 100M;
    }
}
