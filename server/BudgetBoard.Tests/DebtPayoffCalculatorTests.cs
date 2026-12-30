using BudgetBoard.Service.Helpers;
using FluentAssertions;

namespace BudgetBoard.IntegrationTests;

public class DebtPayoffCalculatorTests
{
    private static readonly DebtPayoffInput _smallDebt = new(Guid.NewGuid(), 500M, 0.05M);
    private static readonly DebtPayoffInput _expensiveDebt = new(Guid.NewGuid(), 2000M, 0.24M);

    [Theory]
    [InlineData(DebtPayoffStrategy.Snowball)]
    [InlineData(DebtPayoffStrategy.Avalanche)]
    public void Calculate_ShouldTargetDebtsInStrategyOrder(DebtPayoffStrategy strategy)
    {
        var result = DebtPayoffCalculator.Calculate([_expensiveDebt, _smallDebt], 300M, strategy);

        var expectedFirst = strategy == DebtPayoffStrategy.Snowball ? _smallDebt : _expensiveDebt;
        result.Status.Should().Be(DebtPayoffStatus.PaidOff);
        result.Debts[0].ID.Should().Be(expectedFirst.ID);
        result.Debts[0].PayoffMonth.Should().BeLessThan(result.Debts[1].PayoffMonth);
        result.Months.Should().Be(result.Debts[1].PayoffMonth);
    }

    [Fact]
    public void Calculate_Avalanche_ShouldPayNoMoreInterestThanSnowball()
    {
        var debts = new[] { _smallDebt, _expensiveDebt };

        var snowball = DebtPayoffCalculator.Calculate(debts, 300M, DebtPayoffStrategy.Snowball);
        var avalanche = DebtPayoffCalculator.Calculate(debts, 300M, DebtPayoffStrategy.Avalanche);

        avalanche.TotalInterest.Should().BeLessThan(snowball.TotalInterest);
    }

    [Fact]
    public void Calculate_ShouldPayOtherDebtsWhatIsUsualAndGiveTheTargetTheRest()
    {
        var target = new DebtPayoffInput(Guid.NewGuid(), 1000M, 0.24M, 50M);
        var other = new DebtPayoffInput(Guid.NewGuid(), 2000M, 0.06M, 80M);

        var result = DebtPayoffCalculator.Calculate(
            [other, target],
            300M,
            DebtPayoffStrategy.Avalanche
        );

        result.Schedule[0].Payments.Select(p => p.Payment).Should().Equal(220M, 80M);
    }

    [Fact]
    public void Calculate_WhenUsualPaymentIsUnknown_ShouldPayOnlyItsInterest()
    {
        var target = new DebtPayoffInput(Guid.NewGuid(), 1000M, 0.24M);
        var other = new DebtPayoffInput(Guid.NewGuid(), 2000M, 0.06M);

        var result = DebtPayoffCalculator.Calculate(
            [other, target],
            300M,
            DebtPayoffStrategy.Avalanche
        );

        result.Schedule[0].Payments.Select(p => p.Payment).Should().Equal(290M, 10M);
    }

    [Fact]
    public void Calculate_WhenPayingLessThanUsual_ShouldStillCoverTheTargetsInterest()
    {
        var target = new DebtPayoffInput(Guid.NewGuid(), 1000M, 0.24M, 50M);
        var other = new DebtPayoffInput(Guid.NewGuid(), 2000M, 0.06M, 500M);

        var result = DebtPayoffCalculator.Calculate(
            [other, target],
            100M,
            DebtPayoffStrategy.Avalanche
        );

        result.Schedule[0].Payments.Select(p => p.Payment).Should().Equal(20M, 80M);
    }

    [Fact]
    public void Calculate_ShouldRollFreedPaymentsIntoNextDebt()
    {
        var first = new DebtPayoffInput(Guid.NewGuid(), 100M, 0M);
        var second = new DebtPayoffInput(Guid.NewGuid(), 500M, 0M);

        var result = DebtPayoffCalculator.Calculate(
            [first, second],
            200M,
            DebtPayoffStrategy.Snowball
        );

        // Month 1 clears the first debt and puts the rest on the second.
        result.Schedule[0].Payments.Select(p => p.Payment).Should().Equal(100M, 100M);
        result.Schedule[1].Payments.Should().ContainSingle().Which.Payment.Should().Be(200M);
        result.Months.Should().Be(3);
        result.TotalInterest.Should().Be(0M);
    }

    [Fact]
    public void Calculate_ShouldAccrueInterestMonthly()
    {
        var debt = new DebtPayoffInput(Guid.NewGuid(), 1000M, 0.12M);

        var result = DebtPayoffCalculator.Calculate([debt], 510M, DebtPayoffStrategy.Avalanche);

        result.Schedule[0].Payments.Single().Interest.Should().Be(10M);
        result.Schedule[0].Payments.Single().Balance.Should().Be(500M);
        result.TotalInterest.Should().Be(15M);
        result.Months.Should().Be(2);
    }

    [Theory]
    [InlineData(0.24, 20)] // Interest equals the payment
    [InlineData(10, 20)] // Balance runs away
    public void Calculate_WhenPaymentCannotBeatInterest_ShouldNeverPayOff(
        decimal rate,
        decimal payment
    )
    {
        var debt = new DebtPayoffInput(Guid.NewGuid(), 1000M, rate);

        var result = DebtPayoffCalculator.Calculate([debt], payment, DebtPayoffStrategy.Snowball);

        result.Status.Should().Be(DebtPayoffStatus.NeverPaidOff);
    }

    [Fact]
    public void Calculate_WhenNothingIsOwed_ShouldBePaidOffImmediately()
    {
        var debt = new DebtPayoffInput(Guid.NewGuid(), 0M, 0.2M);

        var result = DebtPayoffCalculator.Calculate([debt], 0M, DebtPayoffStrategy.Snowball);

        result.Status.Should().Be(DebtPayoffStatus.PaidOff);
        result.Months.Should().Be(0);
    }

    [Fact]
    public void CalculateRequiredMonthlyPayment_ShouldReturnSmallestPaymentThatIsInTime()
    {
        var debts = new[] { _smallDebt, _expensiveDebt };

        var payment = DebtPayoffCalculator.CalculateRequiredMonthlyPayment(
            debts,
            12,
            DebtPayoffStrategy.Avalanche
        );

        var onTime = DebtPayoffCalculator.Calculate(
            debts,
            payment!.Value,
            DebtPayoffStrategy.Avalanche
        );
        var oneCentLess = DebtPayoffCalculator.Calculate(
            debts,
            payment.Value - 0.01M,
            DebtPayoffStrategy.Avalanche
        );
        onTime.Months.Should().Be(12);
        oneCentLess.Months.Should().Be(13);
    }

    [Fact]
    public void CalculateRequiredMonthlyPayment_WhenNoMonthsRemain_ShouldReturnNull()
    {
        DebtPayoffCalculator
            .CalculateRequiredMonthlyPayment([_smallDebt], 0, DebtPayoffStrategy.Snowball)
            .Should()
            .BeNull();
    }
}
