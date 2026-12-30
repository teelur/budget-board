using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class GoalPayoffStrategyTests
{
    private static readonly DateOnly _today = new(2026, 12, 15);

    [Fact]
    public async Task ReadGoalsAsync_WithStrategy_ShouldReturnPayoffPlan()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(accounts, GoalPayoffStrategy.Snowball, monthly: 600M)
        );

        var goal = (await service.ReadGoalsAsync(helper.demoUser.Id, false)).Single();

        var plan = goal.PayoffPlan!;
        plan.Status.Should().Be(GoalPayoffPlanStatus.PaidOff);
        plan.MonthlyPayment.Should().Be(600M);
        plan.Debts.Select(d => d.AccountID).Should().Equal(accounts[0].ID, accounts[1].ID);
        plan.Balances[0].Balance.Should().Be(3600M);
        plan.Balances[^1].Balance.Should().Be(0M);
        plan.PayoffDate.Should().Be(plan.Balances[^1].Date);
        goal.CompleteDate.Should().Be(plan.PayoffDate!.Value);
        plan.OtherStrategyTotalInterest.Should().NotBeNull();
    }

    [Fact]
    public async Task ReadGoalsAsync_WithStrategyAndTargetDate_ShouldSolveForMonthlyPayment()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        var target = _today.AddMonths(12);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(accounts, GoalPayoffStrategy.Avalanche, completeDate: target)
        );

        var goal = (await service.ReadGoalsAsync(helper.demoUser.Id, false)).Single();

        goal.CompleteDate.Should().Be(target);
        goal.MonthlyContribution.Should().Be(goal.PayoffPlan!.MonthlyPayment);
        goal.PayoffPlan.PayoffDate.Should().Be(new DateOnly(2027, 12, 1));
    }

    [Fact]
    public async Task ReadPayoffPlanAsync_ShouldForecastTriedPaymentWithoutSavingIt()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(accounts, GoalPayoffStrategy.Snowball, monthly: 300M)
        );
        var id = helper.UserDataContext.Goals.Single().ID;

        var slower = await service.ReadPayoffPlanAsync(helper.demoUser.Id, id, 200M);
        var faster = await service.ReadPayoffPlanAsync(helper.demoUser.Id, id, 600M);
        var never = await service.ReadPayoffPlanAsync(helper.demoUser.Id, id, 10M);

        faster!.Months.Should().BeLessThan(slower!.Months);
        never!.Status.Should().Be(GoalPayoffPlanStatus.NeverPaidOff);
        never.PayoffDate.Should().BeNull();
        never.Debts.Select(d => d.AccountID).Should().Equal(accounts[0].ID, accounts[1].ID);
        helper.UserDataContext.Goals.Single().MonthlyContribution.Should().Be(300M);
    }

    [Fact]
    public async Task ReadGoalsAsync_ShouldUseRecordedPaymentsAsUsualPayments()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        foreach (var account in accounts)
        {
            var transaction = new Transaction
            {
                AccountID = account.ID,
                Amount = 100M,
                Date = _today.AddMonths(-1),
                Source = TransactionSource.Manual,
            };
            account.Transactions.Add(transaction);
            helper.UserDataContext.Transactions.Add(transaction);
        }
        helper.UserDataContext.SaveChanges();
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(accounts, GoalPayoffStrategy.Snowball, monthly: 300M)
        );

        var plan = (await service.ReadGoalsAsync(helper.demoUser.Id, false)).Single().PayoffPlan!;

        plan.UsualMonthlyPayment.Should().Be(200M);
        plan.IsRough.Should().BeFalse();
    }

    [Fact]
    public async Task ReadGoalsAsync_WithOneDebtAndNoStrategy_ShouldStillForecast()
    {
        var (helper, service, accounts) = Arrange(-1200M);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(accounts, null, monthly: 100M)
        );

        var goal = (await service.ReadGoalsAsync(helper.demoUser.Id, false)).Single();

        goal.PayoffStrategy.Should().BeNull();
        goal.PayoffPlan!.Status.Should().Be(GoalPayoffPlanStatus.PaidOff);
        goal.PayoffPlan.IsRough.Should().BeFalse();
        goal.PayoffPlan.OtherStrategyTotalInterest.Should().BeNull();
    }

    [Fact]
    public async Task ReadGoalsAsync_WithCompletedStrategyGoal_ShouldNotForecast()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(accounts, GoalPayoffStrategy.Snowball, monthly: 300M)
        );
        var id = helper.UserDataContext.Goals.Single().ID;
        await service.CompleteGoalAsync(helper.demoUser.Id, id, _today);

        var goal = (await service.ReadGoalsAsync(helper.demoUser.Id, false)).Single();

        goal.PayoffStrategy.Should().Be(GoalPayoffStrategy.Snowball);
        goal.PayoffPlan.Should().BeNull();
    }

    [Theory]
    [InlineData("fastest", -1000)]
    [InlineData(GoalPayoffStrategy.Snowball, 1000)]
    public async Task CreateGoalAsync_WhenStrategyDoesNotApply_ShouldThrowError(
        string strategy,
        decimal balance
    )
    {
        var (helper, service, accounts) = Arrange(balance);

        var act = () =>
            service.CreateGoalAsync(
                helper.demoUser.Id,
                CreateRequest(accounts, strategy, monthly: 100M)
            );

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalInvalidPayoffStrategyError");
    }

    [Fact]
    public async Task UpdateGoalAsync_ShouldSetAndClearStrategy()
    {
        var (helper, service, accounts) = Arrange(-1000M);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(accounts, null, monthly: 100M)
        );
        var id = helper.UserDataContext.Goals.Single().ID;

        await service.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = id, PayoffStrategy = GoalPayoffStrategy.Avalanche }
        );
        helper
            .UserDataContext.Goals.Single()
            .PayoffStrategy.Should()
            .Be(GoalPayoffStrategy.Avalanche);

        await service.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = id, PayoffStrategy = (string?)null }
        );
        helper.UserDataContext.Goals.Single().PayoffStrategy.Should().BeNull();
    }

    private static GoalCreateRequest CreateRequest(
        IReadOnlyList<Account> accounts,
        string? strategy,
        decimal? monthly = null,
        DateOnly? completeDate = null
    ) =>
        new()
        {
            Name = "Debt free",
            Amount = 0,
            AccountIds = [.. accounts.Select(a => a.ID)],
            MonthlyContribution = monthly,
            CompleteDate = completeDate,
            PayoffStrategy = strategy,
        };

    private static (TestHelper, GoalService, List<Account>) Arrange(params decimal[] balances)
    {
        var helper = new TestHelper();
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(n => n.Today).Returns(_today);
        var service = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>()
        );

        var accounts = new AccountFaker(helper.demoUser.Id).Generate(balances.Length);
        for (var i = 0; i < balances.Length; i++)
        {
            accounts[i].InterestRate = 0.1M;
            var balance = new BalanceFaker([accounts[i].ID]).Generate();
            balance.AccountID = accounts[i].ID;
            balance.Date = _today;
            balance.Amount = balances[i];
            accounts[i].Balances.Add(balance);
            helper.UserDataContext.Balances.Add(balance);
        }
        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        return (helper, service, accounts);
    }
}
