using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class GoalServiceTests
{
    #region CreateGoalAsync
    [Fact]
    public async Task CreateGoalAsync_WhenApplyExistingBalanceTowardsGoalIsFalse_ShouldCreateGoalWithInitialAmountAsSumOfAccountBalances()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        var today = fakeNowProvider.Today;
        var aMonthAgo = today.AddMonths(-1);
        var expectedBalance = 0.0M;
        foreach (var account in accounts)
        {
            var balanceFaker = new BalanceFaker([account.ID]);
            var latestBalance = balanceFaker.Generate();
            latestBalance.AccountID = account.ID;
            latestBalance.Date = today;
            expectedBalance += latestBalance.Amount;

            var olderBalance = balanceFaker.Generate();
            olderBalance.AccountID = account.ID;
            olderBalance.Date = aMonthAgo;

            var futureBalance = balanceFaker.Generate();
            futureBalance.AccountID = account.ID;
            futureBalance.Date = today.AddDays(1);
            futureBalance.Amount = latestBalance.Amount + 1000;
            account.Balances.Add(latestBalance);
            account.Balances.Add(olderBalance);
            account.Balances.Add(futureBalance);

            helper.UserDataContext.Balances.AddRange(latestBalance, olderBalance, futureBalance);
        }

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = null,
            CompleteDate = fakeNowProvider.Today.AddMonths(6),
            ApplyExistingBalanceTowardsGoal = false,
            AccountIds = [.. accounts.Select(a => a.ID)],
        };

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, goal);

        // Assert
        var addedGoal = helper.UserDataContext.Goals.Single();
        addedGoal.Name.Should().Be(goal.Name);
        addedGoal.CompleteDate.Should().Be(goal.CompleteDate);
        addedGoal.Amount.Should().Be(goal.Amount);
        addedGoal.InitialAmount.Should().Be(expectedBalance);
        addedGoal.MonthlyContribution.Should().Be(goal.MonthlyContribution);
        addedGoal.Completed.Should().BeNull();
        addedGoal.Accounts.Should().BeEquivalentTo(accounts);
    }

    [Fact]
    public async Task CreateGoalAsync_WhenApplyExistingBalanceTowardsGoalIsTrue_ShouldCreateGoalWithInitialAmountAsZero()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        foreach (var account in accounts)
        {
            var balanceFaker = new BalanceFaker([account.ID]);
            var balance = balanceFaker.Generate();
            balance.AccountID = account.ID;
            account.Balances.Add(balance);

            helper.UserDataContext.Balances.Add(balance);
        }

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = null,
            CompleteDate = fakeNowProvider.Today.AddMonths(6),
            ApplyExistingBalanceTowardsGoal = true,
            AccountIds = [.. accounts.Select(a => a.ID)],
        };

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, goal);

        // Assert
        var addedGoal = helper.UserDataContext.Goals.Single();
        addedGoal.Name.Should().Be(goal.Name);
        addedGoal.CompleteDate.Should().Be(goal.CompleteDate);
        addedGoal.Amount.Should().Be(goal.Amount);
        addedGoal.InitialAmount.Should().Be(0);
        addedGoal.MonthlyContribution.Should().Be(goal.MonthlyContribution);
        addedGoal.Completed.Should().BeNull();
        addedGoal.Accounts.Should().BeEquivalentTo(accounts);
    }

    [Fact]
    public async Task CreateGoalAsync_WhenAccountHasNoBalance_ShouldDefaultToZero()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = null,
            CompleteDate = fakeNowProvider.Today.AddMonths(6),
            ApplyExistingBalanceTowardsGoal = false,
            AccountIds = [.. accounts.Select(a => a.ID)],
        };

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, goal);

        // Assert
        var addedGoal = helper.UserDataContext.Goals.Single();
        addedGoal.InitialAmount.Should().Be(0);
    }

    [Fact]
    public async Task CreateGoalAsync_WhenNullCompleteDate_ShouldUseMonthlyContribution()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = 100,
            CompleteDate = null,
            ApplyExistingBalanceTowardsGoal = true,
            AccountIds = [.. accounts.Select(a => a.ID)],
        };

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, goal);

        // Assert
        var addedGoal = helper.UserDataContext.Goals.Single();
        addedGoal.MonthlyContribution.Should().Be(goal.MonthlyContribution);
        addedGoal.CompleteDate.Should().BeNull();
    }

    [Fact]
    public async Task CreateGoalAsync_InvalidUserId_ThrowsGoalCreateInvalidUserError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = 100,
            CompleteDate = fakeNowProvider.Today.AddMonths(6),
            ApplyExistingBalanceTowardsGoal = true,
            AccountIds = [Guid.NewGuid()],
        };

        // Act
        Func<Task> act = async () => await goalService.CreateGoalAsync(Guid.NewGuid(), goal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidUserError");
    }

    [Fact]
    public async Task CreateGoalAsync_WhenNoMonthlyContributionOrCompleteDate_ShouldThrowGoalMissingContributionOrDateError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = null,
            CompleteDate = null,
            ApplyExistingBalanceTowardsGoal = true,
            AccountIds = [.. accounts.Select(a => a.ID)],
        };

        // Act
        Func<Task> act = async () => await goalService.CreateGoalAsync(helper.demoUser.Id, goal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalMissingContributionOrDateError");
    }

    [Fact]
    public async Task CreateGoalAsync_WhenMonthlyContributionAndCompleteDate_ShouldThrowGoalBothDateAndContributionError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = 100,
            CompleteDate = fakeNowProvider.Today.AddMonths(6),
            ApplyExistingBalanceTowardsGoal = true,
            AccountIds = [.. accounts.Select(a => a.ID)],
        };

        // Act
        Func<Task> act = async () => await goalService.CreateGoalAsync(helper.demoUser.Id, goal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalBothDateAndContributionError");
    }

    [Fact]
    public async Task CreateGoalAsync_WhenCompleteDateIsInPast_ShouldThrowGoalCreateInPastError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock(DateTime.Today.AddDays(-1));
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.SaveChanges();

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = null,
            CompleteDate = fakeNowProvider.Today.AddDays(-1),
            ApplyExistingBalanceTowardsGoal = true,
            AccountIds = [.. accounts.Select(a => a.ID)],
        };

        // Act
        Func<Task> act = async () => await goalService.CreateGoalAsync(helper.demoUser.Id, goal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalCreateInPastError");
    }

    [Fact]
    public async Task CreateGoalAsync_WhenNoAccounts_ShouldThrowGoalCreateNoAccountsError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = null,
            CompleteDate = fakeNowProvider.Today.AddMonths(6),
            ApplyExistingBalanceTowardsGoal = true,
            AccountIds = [],
        };

        // Act
        Func<Task> act = async () => await goalService.CreateGoalAsync(helper.demoUser.Id, goal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalCreateNoAccountsError");
    }

    [Fact]
    public async Task CreateGoalAsync_InvalidAccountId_ThrowsGoalCreateInvalidAccountError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var goal = new GoalCreateRequest
        {
            Name = "Test Goal",
            Amount = 1000,
            MonthlyContribution = null,
            CompleteDate = fakeNowProvider.Today.AddMonths(6),
            ApplyExistingBalanceTowardsGoal = true,
            AccountIds = [Guid.NewGuid()],
        };

        // Act
        Func<Task> act = async () => await goalService.CreateGoalAsync(helper.demoUser.Id, goal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalCreateInvalidAccountError");
    }
    #endregion

    #region ReadGoalsAsync
    [Fact]
    public async Task ReadGoalsAsync_WhenValidData_ShouldReturnGoal()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.CompleteDate = fakeNowProvider.Today.AddMonths(6);
        goal.MonthlyContribution = null;
        goal.Accounts = accounts;
        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        var readGoal = result.Single();
        readGoal.ID.Should().Be(goal.ID);
        readGoal.Name.Should().Be(goal.Name);
        readGoal.CompleteDate.Should().Be(goal.CompleteDate);
        readGoal.IsCompleteDateEditable.Should().Be(true);
        readGoal.Amount.Should().Be(goal.Amount);
        readGoal.InitialAmount.Should().Be(goal.InitialAmount);
        readGoal.MonthlyContribution.Should().NotBe(0);
        readGoal.IsMonthlyContributionEditable.Should().Be(false);
        readGoal.InterestRate.Should().Be(0);
        readGoal.Completed.Should().Be(goal.Completed);
        readGoal
            .Accounts.Should()
            .BeEquivalentTo(accounts.Select(a => new AccountResponse(a, fakeNowProvider.Today)));
        readGoal.UserID.Should().Be(goal.UserID);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(0.48, 6)]
    public async Task ReadGoalsAsync_WhenInitialBalanceExcluded_ShouldAddItToTargetBalance(
        double interestRate,
        int monthsToPayoff
    )
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.InterestRate = (decimal)interestRate;

        var balanceFaker = new BalanceFaker([account.ID]);

        var balance0 = balanceFaker.Generate();
        balance0.Amount = 42000;
        balance0.Date = fakeNowProvider.Today;

        var futureBalance = balanceFaker.Generate();
        futureBalance.Amount = 142000;
        futureBalance.Date = fakeNowProvider.Today.AddDays(1);

        account.Balances = [balance0, futureBalance];

        helper.UserDataContext.Balances.AddRange(balance0, futureBalance);
        helper.UserDataContext.Accounts.Add(account);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();

        goal.Accounts = [account];
        goal.CompleteDate = null;
        goal.Amount = 62000;
        goal.InitialAmount = 10000;
        goal.MonthlyContribution = 3000;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result
            .Single()
            .CompleteDate.Should()
            .Be(
                new DateOnly(
                    fakeNowProvider.Today.AddMonths(monthsToPayoff).Year,
                    fakeNowProvider.Today.AddMonths(monthsToPayoff).Month,
                    1
                )
            );
    }

    // This test is created with an APR of 48%. The expected values were validated with an online calculator.
    [Theory]
    [InlineData(-54080, -60000, 0, 33)]
    [InlineData(32000, 0, 600000, 47)]
    public async Task ReadGoalsAsync_WhenNoCompleteDate_ShouldEstimateCompleteDate(
        int balance,
        int goalInitialAmount,
        int goalTargetAmount,
        int monthsToPayoff
    )
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.InterestRate = 0.48M;

        var balanceFaker = new BalanceFaker([account.ID]);

        var balance0 = balanceFaker.Generate();
        balance0.Amount = balance;
        balance0.Date = fakeNowProvider.Today;

        var futureBalance = balanceFaker.Generate();
        futureBalance.Amount = balance + 100000;
        futureBalance.Date = fakeNowProvider.Today.AddDays(1);

        account.Balances = [balance0, futureBalance];

        helper.UserDataContext.Balances.AddRange(balance0, futureBalance);
        helper.UserDataContext.Accounts.Add(account);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();

        goal.Accounts = [account];
        goal.CompleteDate = null;
        goal.Amount = goalTargetAmount;
        goal.InitialAmount = goalInitialAmount;
        goal.MonthlyContribution = 3000;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result
            .Single()
            .CompleteDate.Should()
            .Be(
                new DateOnly(
                    fakeNowProvider.Today.AddMonths(monthsToPayoff).Year,
                    fakeNowProvider.Today.AddMonths(monthsToPayoff).Month,
                    1
                )
            );
    }

    [Theory]
    [InlineData(2000)]
    [InlineData(1000)]
    public async Task ReadGoalsAsync_ShouldReturnUnixEpochWhenInterestOutpacesPayments(
        int monthlyContribution
    )
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.InterestRate = 0.48M;

        var balanceFaker = new BalanceFaker([account.ID]);

        var balance0 = balanceFaker.Generate();
        balance0.Amount = -50000;
        balance0.Date = fakeNowProvider.Today;

        var futureBalance = balanceFaker.Generate();
        futureBalance.Amount = -60000;
        futureBalance.Date = fakeNowProvider.Today.AddDays(1);

        account.Balances = [balance0, futureBalance];

        helper.UserDataContext.Balances.AddRange(balance0, futureBalance);
        helper.UserDataContext.Accounts.Add(account);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();

        goal.Accounts = [account];
        goal.CompleteDate = null;
        goal.Amount = 0;
        goal.InitialAmount = -60000;
        goal.MonthlyContribution = monthlyContribution;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().CompleteDate.Should().Be(DateOnly.FromDateTime(DateTime.UnixEpoch));
    }

    // This test is created with an APR of 48%. The expected values were validated with an online calculator.
    [Theory]
    [InlineData(-54080, -60000, 0, 2390)]
    [InlineData(32000, 0, 600000, 1106)]
    public async Task ReadGoalsAsync_WhenNoMonthlyContribution_ShouldEstimateMonthlyContribution(
        int balance,
        int goalInitialAmount,
        int goalTargetAmount,
        decimal monthlyContribution
    )
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();
        account.InterestRate = 0.48M;

        var balanceFaker = new BalanceFaker([account.ID]);

        var balance0 = balanceFaker.Generate();
        balance0.Amount = balance;
        balance0.Date = fakeNowProvider.Today;

        var futureBalance = balanceFaker.Generate();
        futureBalance.Amount = balance + 100000;
        futureBalance.Date = fakeNowProvider.Today.AddDays(1);

        account.Balances = [balance0, futureBalance];

        helper.UserDataContext.Balances.AddRange(balance0, futureBalance);
        helper.UserDataContext.Accounts.Add(account);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();

        goal.Accounts = [account];
        goal.CompleteDate = fakeNowProvider.Today.AddYears(5);
        goal.Amount = goalTargetAmount;
        goal.InitialAmount = goalInitialAmount;
        goal.MonthlyContribution = null;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().MonthlyContribution.Should().BeApproximately(monthlyContribution, 1);
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenTransactionData_ShouldReturnProgressForMonth()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock(new DateTime(2026, 11, 15));
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        var transactionFaker = new TransactionFaker([account.ID]);
        var transaction = transactionFaker.Generate();
        transaction.AccountID = account.ID;
        transaction.Date = fakeNowProvider.Today;
        transaction.Amount = 3000;

        var futureTransaction = transactionFaker.Generate();
        futureTransaction.AccountID = account.ID;
        futureTransaction.Date = fakeNowProvider.Today.AddDays(1);
        futureTransaction.Amount = 4000;

        var otherMonthTransaction = transactionFaker.Generate();
        otherMonthTransaction.AccountID = account.ID;
        otherMonthTransaction.Date = fakeNowProvider.Today.AddMonths(-1);
        otherMonthTransaction.Amount = 2000;

        var otherYearTransaction = transactionFaker.Generate();
        otherYearTransaction.AccountID = account.ID;
        otherYearTransaction.Date = fakeNowProvider.Today.AddYears(-1);
        otherYearTransaction.Amount = 1000;

        account.Transactions.Add(transaction);
        account.Transactions.Add(futureTransaction);
        account.Transactions.Add(otherMonthTransaction);
        account.Transactions.Add(otherYearTransaction);

        helper.UserDataContext.Transactions.Add(transaction);
        helper.UserDataContext.Transactions.Add(futureTransaction);
        helper.UserDataContext.Transactions.Add(otherMonthTransaction);
        helper.UserDataContext.Transactions.Add(otherYearTransaction);

        var balanceFaker = new BalanceFaker([account.ID]);
        var balance0 = balanceFaker.Generate();
        balance0.Amount = 30000;
        balance0.Date = fakeNowProvider.Today;

        var futureBalance = balanceFaker.Generate();
        futureBalance.Amount = 40000;
        futureBalance.Date = fakeNowProvider.Today.AddDays(1);

        account.Balances = [balance0, futureBalance];

        helper.UserDataContext.Balances.AddRange(balance0, futureBalance);
        helper.UserDataContext.Accounts.Add(account);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();

        goal.Accounts = [account];
        goal.CompleteDate = null;
        goal.Amount = 50000;
        goal.InitialAmount = 10000;
        goal.MonthlyContribution = 3000;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().MonthlyContributionProgress.Should().BeApproximately(3000, 1);
        result.Single().PercentComplete.Should().BeApproximately(40.0M, 0.01M);
        result
            .Single()
            .CompleteDate.Should()
            .Be(
                new DateOnly(fakeNowProvider.Today.Year, fakeNowProvider.Today.Month, 1).AddMonths(
                    10
                )
            );
        result.Single().Accounts.Single().CurrentBalance.Should().Be(30000);
        result.Single().Accounts.Single().BalanceDate.Should().Be(fakeNowProvider.Today);
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenFutureBalanceIsLatest_ShouldUseTodayBalancesForInterestRate()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock(new DateTime(2026, 11, 15));
        var goalService = CreateGoalService(
            helper.UserDataContext,
            fakeNowProvider,
            Mock.Of<INotificationDispatcher>()
        );
        var today = fakeNowProvider.Today;

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var firstAccount = accountFaker.Generate();
        firstAccount.InterestRate = 0.1M;
        firstAccount.Balances.Add(
            new Balance
            {
                AccountID = firstAccount.ID,
                Date = today,
                Amount = 1000,
            }
        );
        firstAccount.Balances.Add(
            new Balance
            {
                AccountID = firstAccount.ID,
                Date = today.AddDays(1),
                Amount = 100000,
            }
        );

        var secondAccount = accountFaker.Generate();
        secondAccount.InterestRate = 0.2M;
        secondAccount.Balances.Add(
            new Balance
            {
                AccountID = secondAccount.ID,
                Date = today,
                Amount = 1000,
            }
        );
        helper.UserDataContext.Accounts.AddRange(firstAccount, secondAccount);
        helper.UserDataContext.Balances.AddRange(
            firstAccount.Balances.Concat(secondAccount.Balances)
        );

        var goal = new GoalFaker(helper.demoUser.Id).Generate();
        goal.Accounts = [firstAccount, secondAccount];
        goal.Amount = 100000;
        goal.InitialAmount = 0;
        goal.CompleteDate = today.AddYears(1);
        goal.MonthlyContribution = null;
        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().InterestRate.Should().BeApproximately(0.15M, 0.0001M);
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenMonthlyContributionIsNull_ShouldReturnUnixEpochForCompleteDate()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.Accounts = accounts;
        goal.CompleteDate = null;
        goal.MonthlyContribution = null;
        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().CompleteDate.Should().Be(DateOnly.FromDateTime(DateTime.UnixEpoch));
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenAccountsHaveNoBalance_ShouldAssumeBalanceOfZeroForCompleteDateCalculation()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goal = new Goal
        {
            Name = "Test Goal",
            CompleteDate = null,
            MonthlyContribution = 100,
            Amount = 5000,
            InitialAmount = 0,
            Accounts = accounts,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result
            .Single()
            .CompleteDate.Should()
            .Be(
                new DateOnly(fakeNowProvider.Today.Year, fakeNowProvider.Today.Month, 1).AddMonths(
                    50
                )
            );
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenAccountsHaveNoBalance_ShouldAssumeBalanceOfZeroForMonthlyContributionCalculation()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goal = new Goal
        {
            Name = "Test Goal",
            CompleteDate = new DateOnly(
                fakeNowProvider.Today.Year,
                fakeNowProvider.Today.Month,
                1
            ).AddMonths(50),
            MonthlyContribution = null,
            Amount = 5000,
            InitialAmount = 0,
            Accounts = accounts,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().MonthlyContribution.Should().Be(100);
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenCompleteDateIsPastDue_ShouldHaveMonthlyContributionOfRestOfLoan()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        var balanceFaker = new BalanceFaker([account.ID]);

        var balance0 = balanceFaker.Generate();
        balance0.Amount = 30000;

        account.Balances = [balance0];

        helper.UserDataContext.Balances.Add(balance0);
        helper.UserDataContext.Accounts.Add(account);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();

        goal.Accounts = [account];
        goal.CompleteDate = fakeNowProvider.Today.AddMonths(-1);
        goal.Amount = 50000;
        goal.InitialAmount = 10000;
        goal.MonthlyContribution = null;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().MonthlyContribution.Should().Be(30000);
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenNoTransactionsForAccount_ShouldNotCalculateMonthlyContributionProgress()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();

        goal.Accounts = [account];
        goal.CompleteDate = fakeNowProvider.Today.AddMonths(20);
        goal.Amount = 50000;
        goal.InitialAmount = 10000;
        goal.MonthlyContribution = 3000;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().MonthlyContributionProgress.Should().Be(0);
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenAmountIsZero_ShouldNotReturnProgress()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        helper.UserDataContext.Accounts.Add(account);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();

        goal.Accounts = [account];
        goal.CompleteDate = fakeNowProvider.Today.AddMonths(20);
        goal.Amount = 0;
        goal.InitialAmount = 10000;
        goal.MonthlyContribution = null;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().PercentComplete.Should().Be(0);
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenPastTarget_ShouldNotReturnAbove100PercentComplete()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var account = accountFaker.Generate();

        var balanceFaker = new BalanceFaker([account.ID]);
        var balance0 = balanceFaker.Generate();
        balance0.Amount = 30000;

        account.Balances = [balance0];

        helper.UserDataContext.Balances.Add(balance0);
        helper.UserDataContext.Accounts.Add(account);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();

        goal.Accounts = [account];
        goal.CompleteDate = fakeNowProvider.Today.AddMonths(20);
        goal.Amount = 10000;
        goal.InitialAmount = 0;
        goal.MonthlyContribution = null;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        var result = await goalService.ReadGoalsAsync(helper.demoUser.Id);

        // Assert
        result.Single().PercentComplete.Should().Be(100);
    }
    #endregion

    #region UpdateGoalAsync
    [Fact]
    public async Task UpdateGoalAsync_WhenNotSpecified_ShouldNotUpdateProperty()
    {
        // Arrange
        var helper = new TestHelper();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.MonthlyContribution = 1000;
        goal.CompleteDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(6));
        goal.Accounts = accounts;

        var oldGoalValues = new Goal
        {
            ID = goal.ID,
            Name = goal.Name,
            Amount = goal.Amount,
            InitialAmount = goal.InitialAmount,
            MonthlyContribution = goal.MonthlyContribution,
            CompleteDate = goal.CompleteDate,
            Accounts = goal.Accounts,
            UserID = goal.UserID,
        };

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = null,
            Amount = null,
        };

        // Act
        await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        var updatedGoalEntity = helper.UserDataContext.Goals.Single();
        updatedGoalEntity.Name.Should().Be(oldGoalValues.Name);
        updatedGoalEntity.Amount.Should().Be(oldGoalValues.Amount);
        updatedGoalEntity.MonthlyContribution.Should().Be(oldGoalValues.MonthlyContribution);
        updatedGoalEntity.CompleteDate.Should().Be(oldGoalValues.CompleteDate);
    }

#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
    public static IEnumerable<object[]> UpdateGoalData =>
        [
            [2000m, null],
            [null, "2099-12-31"],
        ];
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.

    [Theory]
    [MemberData(nameof(UpdateGoalData))]
    public async Task UpdateGoalAsync_WhenValidData_ShouldUpdateData(
        decimal? monthlyContribution,
        string? completeDate
    )
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.MonthlyContribution = 1000;
        goal.CompleteDate = null;
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = "Updated Goal Name",
            Amount = 2000,
            MonthlyContribution = monthlyContribution,
            CompleteDate = completeDate is not null ? DateOnly.Parse(completeDate) : null,
        };

        // Act
        await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        var updatedGoalEntity = helper.UserDataContext.Goals.Single();
        updatedGoalEntity.Name.Should().Be(updatedGoal.Name);
        updatedGoalEntity.Amount.Should().Be(updatedGoal.Amount);
        updatedGoalEntity.MonthlyContribution.Should().Be(monthlyContribution);
        updatedGoalEntity
            .CompleteDate.Should()
            .Be(completeDate is not null ? DateOnly.Parse(completeDate) : null);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenCompleteDateIsValidButMonthlyContributionNotSpecified_ShouldUpdateCompleteDate()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.MonthlyContribution = null;
        goal.CompleteDate = fakeNowProvider.Today.AddMonths(6);
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = "Updated Goal Name",
            Amount = 2000,
            CompleteDate = fakeNowProvider.Today.AddMonths(12),
        };

        // Act
        await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        var updatedGoalEntity = helper.UserDataContext.Goals.Single();
        updatedGoalEntity.Name.Should().Be(updatedGoal.Name);
        updatedGoalEntity.Amount.Should().Be(updatedGoal.Amount);
        updatedGoalEntity.MonthlyContribution.Should().BeNull();
        updatedGoalEntity.CompleteDate.Should().Be(updatedGoal.CompleteDate.Value);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenMonthlyContributionIsNull_ShouldAllowUpdate()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.MonthlyContribution = 1000;
        goal.CompleteDate = null;
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = "Updated Goal Name",
            Amount = 2000,
            MonthlyContribution = null,
            CompleteDate = fakeNowProvider.Today.AddMonths(6),
        };

        // Act
        await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        var updatedGoalEntity = helper.UserDataContext.Goals.Single();
        updatedGoalEntity.Name.Should().Be(updatedGoal.Name);
        updatedGoalEntity.Amount.Should().Be(updatedGoal.Amount);
        updatedGoalEntity.MonthlyContribution.Should().BeNull();
        updatedGoalEntity.CompleteDate.Should().Be(updatedGoal.CompleteDate.Value);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenCompleteDateIsNull_ShouldAllowUpdate()
    {
        // Arrange
        var helper = new TestHelper();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.MonthlyContribution = null;
        goal.CompleteDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(6));
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = "Updated Goal Name",
            Amount = 2000,
            MonthlyContribution = 100,
            CompleteDate = null,
        };

        // Act
        await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        var updatedGoalEntity = helper.UserDataContext.Goals.Single();
        updatedGoalEntity.Name.Should().Be(updatedGoal.Name);
        updatedGoalEntity.Amount.Should().Be(updatedGoal.Amount);
        updatedGoalEntity.MonthlyContribution.Should().Be(updatedGoal.MonthlyContribution.Value);
        updatedGoalEntity.CompleteDate.Should().Be(updatedGoal.CompleteDate.Value);
    }

    [Fact]
    public async Task UpdateGoalAsync_InvalidGoalId_ShouldThrowGoalNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var updatedGoal = new GoalUpdateRequest
        {
            ID = Guid.NewGuid(),
            Name = "Updated Goal Name",
            Amount = 2000,
            MonthlyContribution = 2000,
            CompleteDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(6)),
        };

        // Act
        Func<Task> act = async () =>
            await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalNotFoundError");
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenTryToEditBothCompleteDateAndMonthlyContribution_ShouldThrowGoalBothDateAndContributionError()
    {
        // Arrange
        var helper = new TestHelper();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.CompleteDate = null;
        goal.MonthlyContribution = 1000;
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = "Updated Goal Name",
            Amount = 2000,
            MonthlyContribution = 2000,
            CompleteDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(6)),
        };

        // Act
        Func<Task> act = async () =>
            await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalBothDateAndContributionError");
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenBothCompleteDateAndMonthlyContributionNull_ShouldThrowGoalMissingContributionOrDateError()
    {
        // Arrange
        var helper = new TestHelper();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.CompleteDate = null;
        goal.MonthlyContribution = null;
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = "Updated Goal Name",
            Amount = 2000,
            MonthlyContribution = null,
            CompleteDate = null,
        };

        // Act
        Func<Task> act = async () =>
            await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalMissingContributionOrDateError");
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenCompleteDateSetToPast_ShouldThrowGoalUpdatePastDateError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = "Updated Goal Name",
            Amount = 2000,
            CompleteDate = fakeNowProvider.Today.AddDays(-1),
        };

        // Act
        Func<Task> act = async () =>
            await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalUpdatePastDateError");
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenCompleteDateSetToPastAndMonthlyContributionNull_ShouldThrowGoalUpdatePastDateError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = "Updated Goal Name",
            Amount = 2000,
            CompleteDate = fakeNowProvider.Today.AddDays(-1),
            MonthlyContribution = null,
        };

        // Act
        Func<Task> act = async () =>
            await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalUpdatePastDateError");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task UpdateGoalAsync_WhenMonthlyContributionInvalid_ShouldThrowGoalUpdateNoMonthlyContributionError(
        int? monthlyContribution
    )
    {
        // Arrange
        var helper = new TestHelper();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var updatedGoal = new GoalUpdateRequest
        {
            ID = goal.ID,
            Name = "Updated Goal Name",
            Amount = 2000,
            MonthlyContribution = monthlyContribution,
        };

        // Act
        Func<Task> act = async () =>
            await goalService.UpdateGoalAsync(helper.demoUser.Id, updatedGoal);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalUpdateNoMonthlyContributionError");
    }
    #endregion

    #region DeleteGoalAsync
    [Fact]
    public async Task DeleteGoalAsync_WhenValidData_ShouldDeleteGoal()
    {
        // Arrange
        var helper = new TestHelper();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.DeleteGoalAsync(helper.demoUser.Id, goal.ID);

        // Assert
        helper.UserDataContext.Goals.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteGoalAsync_WhenInvalidGoal_ShouldThrowGoalNotFoundError()
    { // Arrange
        var helper = new TestHelper();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            Mock.Of<INowProvider>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        // Act
        Func<Task> act = async () =>
            await goalService.DeleteGoalAsync(helper.demoUser.Id, Guid.NewGuid());

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalNotFoundError");
    }
    #endregion

    #region CompleteGoalAsync
    [Fact]
    public async Task CompleteGoalAsync_WhenIncomplete_ShouldMarkComplete()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var dispatcher = new Mock<INotificationDispatcher>();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            dispatcher.Object,
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.Accounts = accounts;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var completedDate = fakeNowProvider.Today.AddDays(-1);
        EntityState? stateAtDispatch = null;
        dispatcher
            .Setup(d => d.DispatchAsync(It.IsAny<NotificationEvent>()))
            .Callback(() => stateAtDispatch = helper.UserDataContext.Entry(goal).State)
            .Returns(Task.CompletedTask);

        // Act
        await goalService.CompleteGoalAsync(helper.demoUser.Id, goal.ID, completedDate);

        // Assert
        helper.UserDataContext.Goals.Should().ContainSingle();
        helper.UserDataContext.Goals.Single().Completed.Should().NotBeNull();
        stateAtDispatch.Should().Be(EntityState.Unchanged);
        dispatcher.Verify(
            d =>
                d.DispatchAsync(
                    It.Is<NotificationEvent>(e =>
                        e.UserId == helper.demoUser.Id
                        && e.Type == NotificationEventTypes.GoalReached
                        && e.FinancialDetails == goal.Name
                        && e.Message == "NotificationGoalReached"
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task CompleteGoalAsync_WhenNotificationFails_PreservesCompletion()
    {
        var helper = new TestHelper();
        var now = CreateNowProviderMock();
        var dispatcher = new Mock<INotificationDispatcher>();
        dispatcher
            .Setup(d => d.DispatchAsync(It.IsAny<NotificationEvent>()))
            .ThrowsAsync(new InvalidOperationException("delivery failed"));
        var service = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            now,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            dispatcher.Object,
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );
        var goal = new GoalFaker(helper.demoUser.Id).Generate();
        goal.Completed = null;
        helper.UserDataContext.Goals.Add(goal);
        await helper.UserDataContext.SaveChangesAsync();

        await service.CompleteGoalAsync(helper.demoUser.Id, goal.ID, now.Today);

        goal.Completed.Should().Be(now.Today);
    }

    [Fact]
    public async Task CompleteGoalAsync_WhenAlreadyComplete_ShouldThrowGoalCompleteAlreadyCompletedError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var dispatcher = new Mock<INotificationDispatcher>();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            dispatcher.Object,
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);
        var goal = goalFaker.Generate();
        goal.Accounts = accounts;
        goal.Completed = fakeNowProvider.Today;

        helper.UserDataContext.Goals.Add(goal);
        helper.UserDataContext.SaveChanges();

        var completedDate = fakeNowProvider.Today.AddDays(-1);

        // Act
        Func<Task> act = async () =>
            await goalService.CompleteGoalAsync(helper.demoUser.Id, goal.ID, completedDate);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalCompleteAlreadyCompletedError");
        dispatcher.Verify(d => d.DispatchAsync(It.IsAny<NotificationEvent>()), Times.Never);
    }

    [Fact]
    public async Task CompleteGoalAsync_WhenInvalidGoal_ShouldThrowGoalNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var completedDate = fakeNowProvider.Today.AddDays(-1);

        // Act
        Func<Task> act = async () =>
            await goalService.CompleteGoalAsync(helper.demoUser.Id, Guid.NewGuid(), completedDate);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalNotFoundError");
    }
    #endregion

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompleteGoalAsync_WhenAnotherRequestCompletesFirst_DispatchesOnce(
        bool completeAutomatically
    )
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<UserDataContext>().UseSqlite(connection).Options;
        await using var firstContext = new UserDataContext(options);
        await using var secondContext = new UserDataContext(options);
        await firstContext.Database.EnsureCreatedAsync();

        var user = new ApplicationUserFaker().Generate();
        var institution = new InstitutionFaker(user.Id).Generate();
        var account = new AccountFaker(user.Id).Generate();
        account.Institution = institution;
        account.InstitutionID = institution.ID;
        account.Balances.Add(
            new Balance
            {
                Amount = 5000,
                Date = new DateOnly(2026, 11, 28),
                AccountID = account.ID,
                Account = account,
            }
        );
        var goal = new GoalFaker(user.Id).Generate();
        goal.Amount = 5000;
        goal.InitialAmount = 0;
        goal.CompleteDate = null;
        goal.MonthlyContribution = 100;
        goal.Completed = null;
        goal.Accounts = [account];

        firstContext.Users.Add(user);
        firstContext.Institutions.Add(institution);
        firstContext.Accounts.Add(account);
        firstContext.Goals.Add(goal);
        await firstContext.SaveChangesAsync();
        await secondContext
            .Goals.Include(currentGoal => currentGoal.Accounts)
            .ThenInclude(currentAccount => currentAccount.Balances)
            .SingleAsync(currentGoal => currentGoal.ID == goal.ID);

        var firstDispatcher = new Mock<INotificationDispatcher>();
        firstDispatcher
            .Setup(dispatcher => dispatcher.DispatchAsync(It.IsAny<NotificationEvent>()))
            .Returns(Task.CompletedTask);
        var secondDispatcher = new Mock<INotificationDispatcher>();
        secondDispatcher
            .Setup(dispatcher => dispatcher.DispatchAsync(It.IsAny<NotificationEvent>()))
            .Returns(Task.CompletedTask);
        var today = new DateOnly(2026, 11, 28);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(today);
        var firstService = CreateGoalService(
            firstContext,
            nowProvider.Object,
            firstDispatcher.Object
        );
        var secondService = CreateGoalService(
            secondContext,
            nowProvider.Object,
            secondDispatcher.Object
        );

        if (completeAutomatically)
        {
            await firstService.CompleteEligibleGoalsAsync(user.Id);
            await secondService.CompleteEligibleGoalsAsync(user.Id);
        }
        else
        {
            await firstService.CompleteGoalAsync(user.Id, goal.ID, today);
            var action = () => secondService.CompleteGoalAsync(user.Id, goal.ID, today);

            await action
                .Should()
                .ThrowAsync<BudgetBoardServiceException>()
                .WithMessage("GoalCompleteAlreadyCompletedError");
        }

        firstDispatcher.Verify(
            dispatcher => dispatcher.DispatchAsync(It.IsAny<NotificationEvent>()),
            Times.Once
        );
        secondDispatcher.Verify(
            dispatcher => dispatcher.DispatchAsync(It.IsAny<NotificationEvent>()),
            Times.Never
        );
        (
            await firstContext
                .Goals.AsNoTracking()
                .SingleAsync(currentGoal => currentGoal.ID == goal.ID)
        )
            .Completed.Should()
            .Be(today);
    }

    #region CompleteEligibleGoalsAsync
    [Fact]
    public async Task CompleteEligibleGoalsAsync_ShouldCompleteEligibleGoals()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var dispatcher = new Mock<INotificationDispatcher>();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            dispatcher.Object,
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        var balanceFaker = new BalanceFaker([.. accounts.Select(a => a.ID)]);
        var newBalance = balanceFaker.Generate();
        newBalance.Amount = 5000;
        newBalance.Date = new DateOnly(fakeNowProvider.Today.Year, fakeNowProvider.Today.Month, 1);
        var balanceAccount = accounts.Single(a => a.ID == newBalance.AccountID);
        balanceAccount.Balances.Add(newBalance);

        var futureBalance = balanceFaker.Generate();
        futureBalance.AccountID = balanceAccount.ID;
        futureBalance.Amount = 11000;
        futureBalance.Date = fakeNowProvider.Today.AddDays(1);
        balanceAccount.Balances.Add(futureBalance);

        helper.UserDataContext.Accounts.AddRange(accounts);
        helper.UserDataContext.Balances.Add(futureBalance);

        var goalFaker = new GoalFaker(helper.demoUser.Id);

        var eligibleGoal = goalFaker.Generate();
        eligibleGoal.Accounts = accounts;
        eligibleGoal.Amount = 5000;
        eligibleGoal.InitialAmount = 0;
        eligibleGoal.CompleteDate = null;

        helper.UserDataContext.Goals.Add(eligibleGoal);

        var ineligibleGoal = goalFaker.Generate();
        ineligibleGoal.Accounts = accounts;
        ineligibleGoal.Amount = 6000;
        ineligibleGoal.InitialAmount = 5000;
        ineligibleGoal.CompleteDate = null;

        helper.UserDataContext.Goals.Add(ineligibleGoal);

        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.CompleteEligibleGoalsAsync(helper.demoUser.Id);

        // Assert
        helper.UserDataContext.Goals.Should().HaveCount(2);
        helper
            .UserDataContext.Goals.Single(g => g.ID == eligibleGoal.ID)
            .Completed.Should()
            .NotBeNull();
        helper
            .UserDataContext.Goals.Single(g => g.ID == ineligibleGoal.ID)
            .Completed.Should()
            .BeNull();
        dispatcher.Verify(
            d =>
                d.DispatchAsync(
                    It.Is<NotificationEvent>(e =>
                        e.UserId == helper.demoUser.Id
                        && e.Type == NotificationEventTypes.GoalReached
                        && e.FinancialDetails == eligibleGoal.Name
                    )
                ),
            Times.Once
        );

        await goalService.CompleteEligibleGoalsAsync(helper.demoUser.Id);
        dispatcher.Verify(d => d.DispatchAsync(It.IsAny<NotificationEvent>()), Times.Once);
    }

    [Fact]
    public async Task CompleteEligibleGoalsAsync_WhenGoalAlreadyCompleted_ShouldNotUpdateCompletedDate()
    {
        // Arrange
        var helper = new TestHelper();
        var fakeNowProvider = CreateNowProviderMock();
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            fakeNowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );

        var accountFaker = new AccountFaker(helper.demoUser.Id);
        var accounts = accountFaker.Generate(5);

        var balanceFaker = new BalanceFaker([.. accounts.Select(a => a.ID)]);
        var newBalance = balanceFaker.Generate();
        newBalance.Amount = 5000;
        newBalance.Date = new DateOnly(fakeNowProvider.Today.Year, fakeNowProvider.Today.Month, 1);
        accounts.Single(a => a.ID == newBalance.AccountID).Balances.Add(newBalance);

        helper.UserDataContext.Accounts.AddRange(accounts);

        var goalFaker = new GoalFaker(helper.demoUser.Id);

        var completedGoal = goalFaker.Generate();
        completedGoal.Accounts = accounts;
        completedGoal.Amount = 5000;
        completedGoal.InitialAmount = 0;
        completedGoal.CompleteDate = null;
        completedGoal.Completed = fakeNowProvider.Today.AddDays(-1);

        helper.UserDataContext.Goals.Add(completedGoal);
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.CompleteEligibleGoalsAsync(helper.demoUser.Id);

        // Assert
        helper
            .UserDataContext.Goals.Single(g => g.ID == completedGoal.ID)
            .Completed.Should()
            .Be(completedGoal.Completed);
    }
    #endregion

    private static INowProvider CreateNowProviderMock(DateTime? dateTime = null)
    {
        var nowProviderMock = new Mock<INowProvider>();
        nowProviderMock
            .Setup(np => np.Today)
            .Returns(
                dateTime.HasValue
                    ? DateOnly.FromDateTime(dateTime.Value)
                    : DateOnly.FromDateTime(DateTime.Today)
            );
        return nowProviderMock.Object;
    }

    private static GoalService CreateGoalService(
        UserDataContext context,
        INowProvider nowProvider,
        INotificationDispatcher dispatcher
    ) =>
        new(
            Mock.Of<ILogger<IGoalService>>(),
            context,
            nowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            dispatcher,
            Mock.Of<ITransactionCategoryService>(),
            Mock.Of<IBudgetService>()
        );
}
