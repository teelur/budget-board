using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using FluentAssertions;

namespace BudgetBoard.IntegrationTests;

public class UsualPaymentEstimatorTests
{
    private static readonly DateOnly _today = new(2026, 12, 15);

    [Fact]
    public void Estimate_ShouldAverageTheLastThreeCompleteMonths()
    {
        var account = CreateAccount(0M, (500M, 4), (100M, 3), (200M, 2), (300M, 1), (900M, 0));

        UsualPaymentEstimator.EstimateDebtPayment(account, 1000M, _today).Should().Be(200M);
    }

    [Fact]
    public void Estimate_WithShortHistory_ShouldOnlyCountMonthsSinceItStarted()
    {
        var account = CreateAccount(0M, (300M, 1));

        UsualPaymentEstimator.EstimateDebtPayment(account, 1000M, _today).Should().Be(300M);
    }

    [Theory]
    [InlineData(-200, 320)] // Spending is taken off the payment
    [InlineData(-20, 500)] // A recorded interest charge is not
    public void Estimate_ShouldSubtractSpendingButNotInterest(decimal charge, decimal expected)
    {
        var account = CreateAccount(0.24M, (500M, 1), (charge, 1));

        UsualPaymentEstimator.EstimateDebtPayment(account, 1000M, _today).Should().Be(expected);
    }

    [Fact]
    public void Estimate_WhenNothingUsable_ShouldReturnNull()
    {
        UsualPaymentEstimator
            .EstimateDebtPayment(CreateAccount(0M), 1000M, _today)
            .Should()
            .BeNull();
        UsualPaymentEstimator
            .EstimateDebtPayment(CreateAccount(0M, (-50M, 1)), 1000M, _today)
            .Should()
            .BeNull();
    }

    [Theory]
    [InlineData(500, 0.12, 490)] // A month's interest is left to the forecast
    [InlineData(-300, 0.12, -300)] // Withdrawals are kept as they are
    public void EstimateContribution_ShouldUseTheNetAmount(
        decimal amount,
        decimal rate,
        decimal expected
    )
    {
        var account = CreateAccount(rate, (amount, 1));

        UsualPaymentEstimator.EstimateContribution(account, 1000M, _today).Should().Be(expected);
    }

    private static Account CreateAccount(
        decimal rate,
        params (decimal Amount, int MonthsAgo)[] transactions
    )
    {
        var account = new Account
        {
            InstitutionID = Guid.NewGuid(),
            UserID = Guid.NewGuid(),
            InterestRate = rate,
        };
        foreach (var (amount, monthsAgo) in transactions)
        {
            account.Transactions.Add(
                new Transaction
                {
                    AccountID = account.ID,
                    Amount = amount,
                    Date = _today.AddMonths(-monthsAgo),
                    Source = TransactionSource.Manual,
                }
            );
        }
        return account;
    }
}
