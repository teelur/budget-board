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
public class GoalForecastTests
{
    private static readonly DateOnly _today = new(2026, 12, 15);

    [Fact]
    public async Task ReadGoalsAsync_WithStrategy_ShouldReturnForecast()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(
                accounts,
                EnumText<GoalPayoffStrategy>.From(GoalPayoffStrategy.Snowball),
                monthly: 600M
            )
        );

        var goal = (await service.ReadGoalsAsync(helper.demoUser.Id)).Single();

        var plan = goal.Forecast!;
        plan.Status.Should().Be(GoalForecastStatus.Reached);
        plan.MonthlyContribution.Should().Be(600M);
        plan.Debts.Select(d => d.AccountID).Should().Equal(accounts[0].ID, accounts[1].ID);
        plan.Balances[0].Balance.Should().Be(3600M);
        plan.Balances[^1].Balance.Should().Be(0M);
        plan.CompletionDate.Should().Be(plan.Balances[^1].Date);
        goal.CompleteDate.Should().Be(plan.CompletionDate!.Value);
        plan.OtherStrategyTotalInterest.Should().NotBeNull();
    }

    [Fact]
    public async Task ReadGoalsAsync_WithStrategyAndTargetDate_ShouldSolveForMonthlyPayment()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        var target = _today.AddMonths(12);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(
                accounts,
                EnumText<GoalPayoffStrategy>.From(GoalPayoffStrategy.Avalanche),
                completeDate: target
            )
        );

        var goal = (await service.ReadGoalsAsync(helper.demoUser.Id)).Single();

        goal.CompleteDate.Should().Be(target);
        goal.MonthlyContribution.Should().Be(goal.Forecast!.MonthlyContribution);
        goal.Forecast.CompletionDate.Should().Be(new DateOnly(2027, 12, 1));
    }

    [Fact]
    public async Task ReadForecastAsync_ShouldForecastTriedPaymentWithoutSavingIt()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(
                accounts,
                EnumText<GoalPayoffStrategy>.From(GoalPayoffStrategy.Snowball),
                monthly: 300M
            )
        );
        var id = helper.UserDataContext.Goals.Single().ID;

        var slower = await service.ReadForecastAsync(helper.demoUser.Id, id, 200M);
        var faster = await service.ReadForecastAsync(helper.demoUser.Id, id, 600M);
        var never = await service.ReadForecastAsync(helper.demoUser.Id, id, 10M);

        faster!.Months.Should().BeLessThan(slower!.Months);
        never!.Status.Should().Be(GoalForecastStatus.NeverReached);
        never.CompletionDate.Should().BeNull();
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
            CreateRequest(
                accounts,
                EnumText<GoalPayoffStrategy>.From(GoalPayoffStrategy.Snowball),
                monthly: 300M
            )
        );

        var plan = (await service.ReadGoalsAsync(helper.demoUser.Id)).Single().Forecast!;

        plan.UsualMonthlyContribution.Should().Be(200M);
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

        var goal = (await service.ReadGoalsAsync(helper.demoUser.Id)).Single();

        goal.PayoffStrategy.Should().BeNull();
        goal.Forecast!.Status.Should().Be(GoalForecastStatus.Reached);
        goal.Forecast.IsRough.Should().BeFalse();
        goal.Forecast.OtherStrategyTotalInterest.Should().BeNull();
    }

    [Fact]
    public async Task ReadGoalsAsync_WithCompletedStrategyGoal_ShouldNotForecast()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(
                accounts,
                EnumText<GoalPayoffStrategy>.From(GoalPayoffStrategy.Snowball),
                monthly: 300M
            )
        );
        var id = helper.UserDataContext.Goals.Single().ID;
        await service.CompleteGoalAsync(helper.demoUser.Id, id, _today);

        var goal = (await service.ReadGoalsAsync(helper.demoUser.Id)).Single();

        goal.PayoffStrategy.Should()
            .Be(EnumText<GoalPayoffStrategy>.From(GoalPayoffStrategy.Snowball));
        goal.Forecast.Should().BeNull();
    }

    [Theory]
    [InlineData("fastest", -1000)]
    [InlineData("snowball", 1000)]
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
            new GoalUpdateRequest
            {
                ID = id,
                PayoffStrategy = EnumText<GoalPayoffStrategy>.From(GoalPayoffStrategy.Avalanche),
            }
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

    [Fact]
    public async Task ReadGoalsAsync_WithSeveralDebtsAndNoStrategy_ShouldForecastThemAsOne()
    {
        var (helper, service, accounts) = Arrange(-1200M, -2400M);
        accounts[0].InterestRate = 0.3M;
        accounts[1].InterestRate = 0M;
        helper.UserDataContext.SaveChanges();
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateRequest(accounts, null, monthly: 600M)
        );

        var forecast = (await service.ReadGoalsAsync(helper.demoUser.Id)).Single().Forecast!;

        // 3600 owed at an average of 10%.
        forecast.Status.Should().Be(GoalForecastStatus.Reached);
        forecast.Balances[1].Balance.Should().Be(3030M);
        forecast.IsRough.Should().BeFalse();
        forecast.OtherStrategyTotalInterest.Should().BeNull();
        forecast.Debts.Should().HaveCount(2).And.OnlyContain(d => d.PayoffDate == null);
    }

    [Fact]
    public async Task ReadGoalsAsync_WithSavingsGoal_ShouldForecastContributionsAndInterest()
    {
        var (helper, service, accounts) = Arrange(1000M);
        accounts[0].InterestRate = 0.12M;
        helper.UserDataContext.SaveChanges();
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateSavingsRequest(accounts, 2000M, monthly: 1000M)
        );

        var goal = (await service.ReadGoalsAsync(helper.demoUser.Id)).Single();

        var forecast = goal.Forecast!;
        forecast.Status.Should().Be(GoalForecastStatus.Reached);
        forecast.Balances.Select(b => b.Balance).Should().Equal(1000M, 2010M, 3030.10M);
        forecast.TotalInterest.Should().Be(30.10M);
        forecast.CompletionDate.Should().Be(new DateOnly(2027, 2, 1));
        forecast.Debts.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadGoalsAsync_WithOverdrawnSavingsAccount_ShouldEarnInterestOnTheRest()
    {
        var (helper, service, accounts) = Arrange(1000M, -900M);
        accounts[0].InterestRate = 0.12M;
        accounts[1].InterestRate = 0M;
        helper.UserDataContext.SaveChanges();
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateSavingsRequest(accounts, 200M, monthly: 100M)
        );

        var forecast = (await service.ReadGoalsAsync(helper.demoUser.Id)).Single().Forecast!;

        forecast.Balances.Select(b => b.Balance).Should().Equal(100M, 210M, 321.10M);
    }

    [Fact]
    public async Task ReadGoalsAsync_WithSavingsTargetDate_ShouldSolveForMonthlyContribution()
    {
        var (helper, service, accounts) = Arrange(1000M);
        accounts[0].InterestRate = 0M;
        helper.UserDataContext.SaveChanges();
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateSavingsRequest(accounts, 1200M, completeDate: _today.AddMonths(12))
        );

        var forecast = (await service.ReadGoalsAsync(helper.demoUser.Id)).Single().Forecast!;

        forecast.MonthlyContribution.Should().Be(100M);
        forecast.CompletionDate.Should().Be(new DateOnly(2027, 12, 1));
    }

    [Fact]
    public async Task ReadForecastAsync_WithSavingsAndNothingAdded_ShouldNeverReachTheTarget()
    {
        var (helper, service, accounts) = Arrange(1000M);
        accounts[0].InterestRate = 0M;
        helper.UserDataContext.SaveChanges();
        await service.CreateGoalAsync(
            helper.demoUser.Id,
            CreateSavingsRequest(accounts, 1200M, monthly: 100M)
        );
        var id = helper.UserDataContext.Goals.Single().ID;

        var forecast = await service.ReadForecastAsync(helper.demoUser.Id, id, 0M);

        forecast!.Status.Should().Be(GoalForecastStatus.NeverReached);
        forecast.CompletionDate.Should().BeNull();
        forecast.Balances.Should().BeEmpty();
    }

    private static GoalCreateRequest CreateSavingsRequest(
        IReadOnlyList<Account> accounts,
        decimal amount,
        decimal? monthly = null,
        DateOnly? completeDate = null
    ) =>
        new()
        {
            Name = "Savings",
            Amount = amount,
            AccountIds = [.. accounts.Select(a => a.ID)],
            MonthlyContribution = monthly,
            CompleteDate = completeDate,
        };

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
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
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
