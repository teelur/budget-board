using Bogus;
using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

[Collection("IntegrationTests")]
public class BudgetServiceTests
{
    #region CreateBudgetsAsync
    [Fact]
    public async Task CreateBudgetsAsync_WhenValidData_ShouldCreateBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budget1 = new BudgetCreateRequest
        {
            Category = "Paycheck",
            Limit = 1000,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };
        var budget2 = new BudgetCreateRequest
        {
            Category = "Bonus",
            Limit = 500,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        // Act
        await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget1, budget2]);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(2);
        var firstBudget = helper.UserDataContext.Budgets.FirstOrDefault(b =>
            b.Category == budget1.Category
        );
        firstBudget.Should().NotBeNull();
        firstBudget.Limit.Should().Be(budget1.Limit);
        firstBudget.Month.Should().Be(budget1.Month);
        var secondBudget = helper.UserDataContext.Budgets.FirstOrDefault(b =>
            b.Category == budget2.Category
        );
        secondBudget.Should().NotBeNull();
        secondBudget.Limit.Should().Be(budget2.Limit);
        secondBudget.Month.Should().Be(budget2.Month);
    }

    [Fact]
    public async Task CreateBudgetsAsync_AutoManageParents_WhenValidData_ShouldCreateBudgetsWithParents()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var today = DateOnly.FromDateTime(DateTime.Today);
        var budgets = new List<BudgetCreateRequest>();
        var newBudget1 = new BudgetCreateRequest
        {
            Category = "Paycheck",
            Limit = 1000,
            Month = today,
        };
        budgets.Add(newBudget1);
        var newBudget2 = new BudgetCreateRequest
        {
            Category = "Bonus",
            Limit = 3000,
            Month = today,
        };
        budgets.Add(newBudget2);
        var newBudget3 = new BudgetCreateRequest
        {
            Category = "Service & Parts",
            Limit = 2000,
            Month = today,
        };
        budgets.Add(newBudget3);

        // Act
        await budgetService.CreateBudgetsAsync(helper.demoUser.Id, budgets, true);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(5);
        var parentBudget1 = helper.UserDataContext.Budgets.Single(b => b.Category == "Income");
        parentBudget1.Limit.Should().Be(newBudget1.Limit + newBudget2.Limit);
        parentBudget1.Month.Should().Be(today);
        var childBudget1 = helper.UserDataContext.Budgets.Single(b => b.Category == "Paycheck");
        childBudget1.Limit.Should().Be(newBudget1.Limit);
        childBudget1.Month.Should().Be(today);
        var childBudget2 = helper.UserDataContext.Budgets.Single(b => b.Category == "Bonus");
        childBudget2.Limit.Should().Be(newBudget2.Limit);
        childBudget2.Month.Should().Be(today);
        var parentBudget2 = helper.UserDataContext.Budgets.Single(b =>
            b.Category == "Auto & Transport"
        );
        parentBudget2.Limit.Should().Be(newBudget3.Limit);
        parentBudget2.Month.Should().Be(today);
        var childBudget3 = helper.UserDataContext.Budgets.Single(b =>
            b.Category == "Service & Parts"
        );
        childBudget3.Limit.Should().Be(newBudget3.Limit);
        childBudget3.Month.Should().Be(today);
    }

    [Fact]
    public async Task CreateBudgetsAsync_AutoManageParents_WhenCategoryIsParent_ShouldNotAddAnother()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budget = new BudgetCreateRequest
        {
            Category = "Income",
            Limit = 1000,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        // Act
        await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget], true);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(1);
        var parentBudget = helper.UserDataContext.Budgets.First(b => b.Category == budget.Category);
        parentBudget.Limit.Should().Be(budget.Limit);
        parentBudget.Month.Should().Be(budget.Month);
    }

    [Fact]
    public async Task CreateBudgetsAsync_AutoManageParents_WhenCategoryHasNoParent_ShouldNotDoubleBudgetLimit()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budget = new BudgetCreateRequest
        {
            Category = "Auto & Transport",
            Limit = 100,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        // Act
        await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget], true);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(1);
        var createdBudget = helper.UserDataContext.Budgets.Single(b =>
            b.Category == "Auto & Transport"
        );
        createdBudget.Category.Should().NotBeNull();
        createdBudget.Month.Should().Be(budget.Month);
        createdBudget.Limit.Should().Be(100);
    }

    [Fact]
    public async Task CreateBudgetsAsync_AutoManageParents_WhenUnknownParentCategory_ShouldThrowFromParentCreation()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var testCategory = new Category
        {
            Value = "Test",
            Parent = "Parent Category That Does Not Exist",
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.TransactionCategories.Add(testCategory);
        await helper.UserDataContext.SaveChangesAsync();

        var budget = new BudgetCreateRequest
        {
            Category = "Test",
            Limit = 123,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        // Act
        Func<Task> act = async () =>
            await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget], true);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage(
                "BudgetCreateCompletedWithErrorsError [BudgetCreateCategoryNotFoundError [Parent Category That Does Not Exist]]"
            );

        helper.UserDataContext.Budgets.Should().HaveCount(1);
        var createdBudget = helper.UserDataContext.Budgets.Single();
        createdBudget.Category.Should().Be(budget.Category);
        createdBudget.Limit.Should().Be(budget.Limit);
    }

    [Fact]
    public async Task CreateBudgetsAsync_InvalidUserGuid_ThrowsException()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budget = new BudgetCreateRequest
        {
            Category = "Paycheck",
            Limit = 1000,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        // Act
        Func<Task> act = async () =>
            await budgetService.CreateBudgetsAsync(Guid.NewGuid(), [budget]);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidUserError");
    }

    [Fact]
    public async Task CreateBudgetsAsync_WhenDuplicateBudget_ShouldThrowBudgetCreateDuplicateError()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var today = DateOnly.FromDateTime(DateTime.Today);
        var category = "Food & Dining";

        var budget1 = new BudgetCreateRequest
        {
            Category = category,
            Limit = 1000,
            Month = today,
        };
        await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget1], false);

        var budget2 = new BudgetCreateRequest
        {
            Category = category,
            Limit = 500,
            Month = today,
        };

        // Act
        Func<Task> act = async () =>
            await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget2], false);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage(
                $"BudgetCreateCompletedWithErrorsError [BudgetCreateDuplicateError [{category}, {today:yyyy-MM}]]"
            );
    }

    [Fact]
    public async Task CreateBudgetsAsync_WhenBudgetForCategoryAlreadyExists_ShouldThrowBudgetCreateDuplicateError()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var today = DateOnly.FromDateTime(DateTime.Today);
        var category = "Food & Dining";

        var budget1 = new BudgetCreateRequest
        {
            Category = category,
            Limit = 1000,
            Month = today,
        };
        await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget1], false);

        var budget2 = new BudgetCreateRequest
        {
            Category = category,
            Limit = 500,
            Month = today,
        };

        // Act
        Func<Task> act = async () =>
            await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget2], false);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage(
                $"BudgetCreateCompletedWithErrorsError [BudgetCreateDuplicateError [{category}, {today:yyyy-MM}]]"
            );
    }

    [Fact]
    public async Task CreateBudgetsAsync_AutoManageParents_WhenCreateChildAndChildAlreadyExists_ShouldCreateParentWithSumOfLimits()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var child1Budget = budgetFaker.Generate();
        child1Budget.Category = "Bonus";
        child1Budget.Limit = 1000;
        child1Budget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(child1Budget);

        var child2Budget = budgetFaker.Generate();
        child2Budget.Category = "Service & Parts";
        child2Budget.Limit = 200;
        child2Budget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(child2Budget);

        var child3Budget = budgetFaker.Generate();
        child3Budget.Category = "Paycheck";
        child3Budget.Limit = 300;
        child3Budget.Month = DateOnly.FromDateTime(DateTime.Today.AddMonths(-1));

        helper.UserDataContext.Budgets.Add(child3Budget);

        helper.UserDataContext.SaveChanges();

        var budget = new BudgetCreateRequest
        {
            Category = "Paycheck",
            Limit = 500,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        // Act
        await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget], true);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(5);
        helper.UserDataContext.Budgets.Should().Contain(b => b.Category == "Income");
        helper
            .UserDataContext.Budgets.Should()
            .Contain(b => b.Limit == child1Budget.Limit + budget.Limit);
    }

    [Fact]
    public async Task CreateBudgetAsync_AutoManageParents_WhenParentCategoryExistsAndHasLimitSmallerThanNewBudget_ShouldUpdateLimit()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var parentBudget = budgetFaker.Generate();
        parentBudget.Category = "Income";
        parentBudget.Limit = 1000;
        parentBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(parentBudget);
        helper.UserDataContext.SaveChanges();

        var budget = new BudgetCreateRequest
        {
            Category = "Paycheck",
            Limit = 200,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        var oldLimit = parentBudget.Limit;

        // Act
        await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget], true);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(2);
        var updatedParentBudget = helper.UserDataContext.Budgets.First(b =>
            b.Category == parentBudget.Category
        );
        updatedParentBudget.Limit.Should().Be(oldLimit + budget.Limit);
        updatedParentBudget.Month.Should().Be(parentBudget.Month);
        var childBudget = helper.UserDataContext.Budgets.First(b => b.Category == budget.Category);
        childBudget.Limit.Should().Be(budget.Limit);
        childBudget.Month.Should().Be(budget.Month);
    }

    [Fact]
    public async Task CreateBudgetAsync_AutoManageParents_WhenParentCategoryExistsAndHasLimitLargerThanNewBudget_ShouldNotUpdateLimit()
    { // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var parentBudget = budgetFaker.Generate();
        parentBudget.Category = "Income";
        parentBudget.Limit = 1000;
        parentBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(parentBudget);
        helper.UserDataContext.SaveChanges();

        var budget = new BudgetCreateRequest
        {
            Category = "Paycheck",
            Limit = 200,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        // Act
        await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget], true);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(2);
        var updatedParentBudget = helper.UserDataContext.Budgets.First(b =>
            b.Category == parentBudget.Category
        );
        updatedParentBudget.Limit.Should().Be(parentBudget.Limit);
        updatedParentBudget.Month.Should().Be(parentBudget.Month);
        var childBudget = helper.UserDataContext.Budgets.First(b => b.Category == budget.Category);
        childBudget.Limit.Should().Be(budget.Limit);
        childBudget.Month.Should().Be(budget.Month);
    }

    [Fact]
    public async Task CreateBudgetsAsync_WhenCategoryIsEmpty_ShouldThrowBudgetCreateCategoryNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budget = new BudgetCreateRequest
        {
            Category = "",
            Limit = 100,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        // Act
        Func<Task> act = async () =>
            await budgetService.CreateBudgetsAsync(helper.demoUser.Id, [budget]);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage(
                "BudgetCreateCompletedWithErrorsError [BudgetCreateCategoryNotFoundError []]"
            );
    }

    [Fact]
    public async Task CreateBudgetsAsync_WithMixOfValidAndInvalid_ShouldThrowBudgetCreateCategoryNotFoundErrorWithPartialCreation()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var validBudget1 = new BudgetCreateRequest
        {
            Category = "Paycheck",
            Limit = 100,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        var invalidBudget = new BudgetCreateRequest
        {
            Category = null!,
            Limit = 200,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        var validBudget2 = new BudgetCreateRequest
        {
            Category = "Bonus",
            Limit = 300,
            Month = DateOnly.FromDateTime(DateTime.Today),
        };

        // Act
        Func<Task> act = async () =>
            await budgetService.CreateBudgetsAsync(
                helper.demoUser.Id,
                [validBudget1, invalidBudget, validBudget2]
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage(
                "BudgetCreateCompletedWithErrorsError [BudgetCreateCategoryNotFoundError []]"
            );
        helper.UserDataContext.Budgets.Should().HaveCount(2);
        var firstBudget = helper.UserDataContext.Budgets.FirstOrDefault(b =>
            b.Category == validBudget1.Category
        );
        firstBudget.Should().NotBeNull();
        firstBudget.Limit.Should().Be(validBudget1.Limit);
        firstBudget.Month.Should().Be(validBudget1.Month);
        var secondBudget = helper.UserDataContext.Budgets.FirstOrDefault(b =>
            b.Category == validBudget2.Category
        );
        secondBudget.Should().NotBeNull();
        secondBudget.Limit.Should().Be(validBudget2.Limit);
        secondBudget.Month.Should().Be(validBudget2.Month);
    }
    #endregion

    #region ReadBudgetsAsync
    [Fact]
    public async Task ReadBudgetsAsync_WhenValidData_ShouldReturnBudgets()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var budgets = budgetFaker.Generate(20);

        helper.UserDataContext.Budgets.AddRange(budgets);
        helper.UserDataContext.SaveChanges();

        var now = DateTime.Now;

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(
            helper.demoUser.Id,
            DateOnly.FromDateTime(now)
        );

        // Assert
        readBudgets
            .Should()
            .HaveCount(budgets.Count(b => b.Month.Month == now.Month && b.Month.Year == now.Year));
        foreach (var budget in readBudgets)
        {
            var expectedBudget = budgets.Single(b => b.ID == budget.ID);
            budget.Category.Should().Be(expectedBudget.Category);
            budget.Limit.Should().Be(expectedBudget.Limit);
            budget.Month.Should().Be(expectedBudget.Month);
            budget.UserID.Should().Be(expectedBudget.UserID);
        }
    }
    #endregion

    #region Rollover
    private const string RolloverCategory = "Groceries";

    private static BudgetService CreateBudgetService(TestHelper helper) =>
        new(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

    private static Budget AddRolloverBudget(
        TestHelper helper,
        DateOnly month,
        decimal limit,
        DateOnly? rolloverStartMonth = null
    )
    {
        var budget = new Budget
        {
            ID = Guid.NewGuid(),
            Category = RolloverCategory,
            Limit = limit,
            RolloverStartMonth = rolloverStartMonth,
            Month = month,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.Budgets.Add(budget);
        return budget;
    }

    private static void AddSpend(
        TestHelper helper,
        Guid accountId,
        DateOnly month,
        decimal spend,
        bool isDeleted = false,
        string category = RolloverCategory,
        string? subcategory = null
    )
    {
        helper.UserDataContext.Transactions.Add(
            new Transaction
            {
                ID = Guid.NewGuid(),
                // Expenses are stored as negative amounts.
                Amount = -spend,
                Date = month,
                Category = category,
                Subcategory = subcategory,
                Source = TransactionSource.Manual,
                AccountID = accountId,
                Deleted = isDeleted ? DateTime.UtcNow : null,
            }
        );
    }

    private static Guid AddAccount(TestHelper helper, bool hideTransactions = false)
    {
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        account.HideTransactions = hideTransactions;
        helper.UserDataContext.Accounts.Add(account);
        return account.ID;
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenRolloverEnabled_ShouldCarryUnspentFromPriorMonth()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400, rolloverStartMonth: january);
        AddSpend(helper, accountId, january.AddDays(9), 250);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, february);

        // Assert
        readBudgets.Should().ContainSingle();
        readBudgets.Single().Rollover.Should().Be(150);
        readBudgets.Single().RolloverStartMonth.Should().Be(january);
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenPriorMonthOverspent_ShouldCarryDeficit()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400, rolloverStartMonth: january);
        AddSpend(helper, accountId, january.AddDays(9), 500);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, february);

        // Assert
        readBudgets.Single().Rollover.Should().Be(-100);
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenRolloverSpansMultipleMonths_ShouldAccumulateBalance()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);
        var march = new DateOnly(2026, 3, 1);
        var april = new DateOnly(2026, 4, 1);

        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400);
        AddRolloverBudget(helper, march, 400);
        AddRolloverBudget(helper, april, 400, rolloverStartMonth: january);
        AddSpend(helper, accountId, january.AddDays(9), 250);
        AddSpend(helper, accountId, february.AddDays(9), 500);
        AddSpend(helper, accountId, march.AddDays(9), 600);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, april);

        // Assert
        // (400 - 250) + (400 - 500) + (400 - 600)
        readBudgets.Single().Rollover.Should().Be(-150);
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenStartMonthIsLater_ShouldExcludeEarlierMonths()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);
        var march = new DateOnly(2026, 3, 1);

        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400);
        AddRolloverBudget(helper, march, 400, rolloverStartMonth: february);
        AddSpend(helper, accountId, january.AddDays(9), 0);
        AddSpend(helper, accountId, february.AddDays(9), 100);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, march);

        // Assert
        // Only February counts; January's unspent 400 is before the start month.
        readBudgets.Single().Rollover.Should().Be(300);
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenStartMonthChanges_ShouldRecalculateFromThatMonth()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);
        var march = new DateOnly(2026, 3, 1);
        var april = new DateOnly(2026, 4, 1);

        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400);
        AddRolloverBudget(helper, march, 400);
        var aprilBudget = AddRolloverBudget(helper, april, 400, rolloverStartMonth: january);
        AddSpend(helper, accountId, january.AddDays(9), 100);
        AddSpend(helper, accountId, february.AddDays(9), 200);
        AddSpend(helper, accountId, march.AddDays(9), 300);
        helper.UserDataContext.SaveChanges();

        // Act
        var fromJanuary = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, april);

        aprilBudget.RolloverStartMonth = march;
        helper.UserDataContext.SaveChanges();

        var fromMarch = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, april);

        // Assert
        // (400-100) + (400-200) + (400-300)
        fromJanuary.Single().Rollover.Should().Be(600);
        // Only March: (400-300)
        fromMarch.Single().Rollover.Should().Be(100);
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenMonthInRangeHasNoBudget_ShouldSkipThatMonth()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);
        var march = new DateOnly(2026, 3, 1);

        AddRolloverBudget(helper, january, 400);
        // No budget for February at all.
        AddRolloverBudget(helper, march, 400, rolloverStartMonth: january);
        AddSpend(helper, accountId, january.AddDays(9), 250);
        AddSpend(helper, accountId, february.AddDays(9), 900);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, march);

        // Assert
        // February is unbudgeted, so its spending does not count against the balance.
        readBudgets.Single().Rollover.Should().Be(150);
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenStartMonthIsNotBeforeBudgetMonth_ShouldNotCarryBalance()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400, rolloverStartMonth: february);
        AddSpend(helper, accountId, january.AddDays(9), 250);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, february);

        // Assert
        readBudgets.Single().Rollover.Should().Be(0);
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenStartMonthPredatesAllBudgets_ShouldClampToEarliest()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400, rolloverStartMonth: new DateOnly(2015, 1, 1));
        AddSpend(helper, accountId, january.AddDays(9), 250);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, february);

        // Assert
        readBudgets.Single().Rollover.Should().Be(150);
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenRolloverDisabled_ShouldNotCarryBalance()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400);
        AddSpend(helper, accountId, january.AddDays(9), 250);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, february);

        // Assert
        readBudgets.Single().Rollover.Should().Be(0);
        readBudgets.Single().RolloverStartMonth.Should().BeNull();
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenRolloverEnabled_ShouldIgnoreHiddenAndDeletedTransactions()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);
        var hiddenAccountId = AddAccount(helper, hideTransactions: true);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400, rolloverStartMonth: january);
        AddSpend(helper, accountId, january.AddDays(9), 100);
        AddSpend(helper, hiddenAccountId, january.AddDays(9), 1000);
        AddSpend(helper, accountId, january.AddDays(9), 500, isDeleted: true);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, february);

        // Assert
        readBudgets.Single().Rollover.Should().Be(300);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenRolloverEnabled_ShouldApplyToLaterMonthsOnly()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);
        var march = new DateOnly(2026, 3, 1);

        var januaryBudget = AddRolloverBudget(helper, january, 400);
        var februaryBudget = AddRolloverBudget(helper, february, 400);
        var marchBudget = AddRolloverBudget(helper, march, 400);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.UpdateBudgetAsync(
            helper.demoUser.Id,
            new BudgetUpdateRequest
            {
                ID = februaryBudget.ID,
                Limit = 400,
                RolloverStartMonth = january,
            }
        );

        // Assert
        januaryBudget.RolloverStartMonth.Should().BeNull();
        februaryBudget.RolloverStartMonth.Should().Be(january);
        marchBudget.RolloverStartMonth.Should().Be(january);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenRolloverDisabled_ShouldDisableLaterMonths()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);
        var march = new DateOnly(2026, 3, 1);

        var februaryBudget = AddRolloverBudget(helper, february, 400, january);
        var marchBudget = AddRolloverBudget(helper, march, 400, january);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.UpdateBudgetAsync(
            helper.demoUser.Id,
            new BudgetUpdateRequest
            {
                ID = februaryBudget.ID,
                Limit = 400,
                RolloverStartMonth = null,
            }
        );

        // Assert
        februaryBudget.RolloverStartMonth.Should().BeNull();
        marchBudget.RolloverStartMonth.Should().BeNull();
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenOnlyLimitChanges_ShouldNotTouchOtherMonths()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);
        var march = new DateOnly(2026, 3, 1);

        var februaryBudget = AddRolloverBudget(helper, february, 400, january);
        var marchBudget = AddRolloverBudget(helper, march, 400, february);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.UpdateBudgetAsync(
            helper.demoUser.Id,
            new BudgetUpdateRequest
            {
                ID = februaryBudget.ID,
                Limit = 500,
                RolloverStartMonth = january,
            }
        );

        // Assert
        marchBudget.RolloverStartMonth.Should().Be(february);
    }

    [Fact]
    public async Task CreateBudgetsAsync_WhenPriorMonthHasRollover_ShouldInheritRollover()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);
        var march = new DateOnly(2026, 3, 1);

        AddRolloverBudget(helper, february, 400, january);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.CreateBudgetsAsync(
            helper.demoUser.Id,
            [
                new BudgetCreateRequest
                {
                    Category = RolloverCategory,
                    Limit = 400,
                    Month = march,
                },
            ]
        );

        // Assert
        helper
            .UserDataContext.Budgets.Single(b => b.Month == march)
            .RolloverStartMonth.Should()
            .Be(january);
    }

    private const string AutoUpdateParentCategory = "Income";

    private static Budget AddBudget(
        TestHelper helper,
        string category,
        decimal limit,
        DateOnly month,
        bool autoUpdateLimit = false
    )
    {
        var budget = new Budget
        {
            Category = category,
            Limit = limit,
            Month = month,
            AutoUpdateLimit = autoUpdateLimit,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.Budgets.Add(budget);
        return budget;
    }

    [Theory]
    [InlineData(true, 450)]
    [InlineData(false, 500)]
    public async Task UpdateBudgetAsync_WhenChildLowered_ShouldOnlyLowerAutoUpdatingParent(
        bool autoUpdateLimit,
        decimal expectedParentLimit
    )
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var month = new DateOnly(2026, 1, 1);

        var parent = AddBudget(helper, AutoUpdateParentCategory, 500, month, autoUpdateLimit);
        AddBudget(helper, "Paycheck", 200, month);
        var child = AddBudget(helper, "Bonus", 300, month);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.UpdateBudgetAsync(
            helper.demoUser.Id,
            new BudgetUpdateRequest { ID = child.ID, Limit = 250 }
        );

        // Assert
        parent.Limit.Should().Be(expectedParentLimit);
        parent.AutoUpdateLimit.Should().Be(autoUpdateLimit);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenAutoUpdateEnabled_ShouldMatchChildrenInThatMonthOnly()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        var januaryParent = AddBudget(helper, AutoUpdateParentCategory, 800, january);
        AddBudget(helper, "Paycheck", 200, january);
        var februaryParent = AddBudget(helper, AutoUpdateParentCategory, 800, february);
        AddBudget(helper, "Paycheck", 200, february);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.UpdateBudgetAsync(
            helper.demoUser.Id,
            new BudgetUpdateRequest
            {
                ID = januaryParent.ID,
                Limit = 800,
                AutoUpdateLimit = true,
            }
        );

        // Assert
        januaryParent.AutoUpdateLimit.Should().BeTrue();
        januaryParent.Limit.Should().Be(200);
        februaryParent.AutoUpdateLimit.Should().BeFalse();
        februaryParent.Limit.Should().Be(800);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenAutoUpdatingParentHasNoChildren_ShouldUseRequestedLimit()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var month = new DateOnly(2026, 1, 1);

        var parent = AddBudget(helper, AutoUpdateParentCategory, 500, month, true);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.UpdateBudgetAsync(
            helper.demoUser.Id,
            new BudgetUpdateRequest { ID = parent.ID, Limit = 300 }
        );

        // Assert
        parent.Limit.Should().Be(300);
    }

    [Fact]
    public async Task DeleteBudgetAsync_WhenParentAutoUpdates_ShouldLowerParent()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var month = new DateOnly(2026, 1, 1);

        var parent = AddBudget(helper, AutoUpdateParentCategory, 500, month, true);
        AddBudget(helper, "Paycheck", 200, month);
        var child = AddBudget(helper, "Bonus", 300, month);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.DeleteBudgetAsync(helper.demoUser.Id, child.ID);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(2);
        parent.Limit.Should().Be(200);
    }

    [Fact]
    public async Task CreateBudgetsAsync_WhenPriorParentAutoUpdates_ShouldInheritAndMatchChildren()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddBudget(helper, AutoUpdateParentCategory, 500, january, true);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.CreateBudgetsAsync(
            helper.demoUser.Id,
            [
                new BudgetCreateRequest
                {
                    Category = AutoUpdateParentCategory,
                    Limit = 500,
                    Month = february,
                },
                new BudgetCreateRequest
                {
                    Category = "Paycheck",
                    Limit = 200,
                    Month = february,
                },
            ]
        );

        // Assert
        var parent = helper.UserDataContext.Budgets.Single(b =>
            b.Category == AutoUpdateParentCategory && b.Month == february
        );
        parent.AutoUpdateLimit.Should().BeTrue();
        parent.Limit.Should().Be(200);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task CreateBudgetsAsync_WhenParentIsCreatedFromChild_ShouldAutoUpdateUnlessTurnedOffEarlier(
        bool? earlierSetting,
        bool expected
    )
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var february = new DateOnly(2026, 2, 1);

        if (earlierSetting.HasValue)
        {
            AddBudget(
                helper,
                AutoUpdateParentCategory,
                500,
                new DateOnly(2026, 1, 1),
                earlierSetting.Value
            );
            helper.UserDataContext.SaveChanges();
        }

        // Act
        await budgetService.CreateBudgetsAsync(
            helper.demoUser.Id,
            [
                new BudgetCreateRequest
                {
                    Category = "Paycheck",
                    Limit = 200,
                    Month = february,
                },
                new BudgetCreateRequest
                {
                    Category = "Bonus",
                    Limit = 300,
                    Month = february,
                },
            ],
            true
        );

        // Assert
        var parent = helper.UserDataContext.Budgets.Single(b =>
            b.Category == AutoUpdateParentCategory && b.Month == february
        );
        parent.AutoUpdateLimit.Should().Be(expected);
        parent.Limit.Should().Be(500);
    }

    [Fact]
    public async Task CreateBudgetsAsync_WhenParentIsCreatedDirectly_ShouldNotAutoUpdate()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        // Act
        await budgetService.CreateBudgetsAsync(
            helper.demoUser.Id,
            [
                new BudgetCreateRequest
                {
                    Category = AutoUpdateParentCategory,
                    Limit = 500,
                    Month = new DateOnly(2026, 1, 1),
                },
            ],
            true
        );

        // Assert
        helper.UserDataContext.Budgets.Single().AutoUpdateLimit.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenParentIsMissing_ShouldCreateAutoUpdatingParent()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var child = AddBudget(helper, "Paycheck", 200, new DateOnly(2026, 1, 1));
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.UpdateBudgetAsync(
            helper.demoUser.Id,
            new BudgetUpdateRequest { ID = child.ID, Limit = 250 }
        );

        // Assert
        var parent = helper.UserDataContext.Budgets.Single(b =>
            b.Category == AutoUpdateParentCategory
        );
        parent.AutoUpdateLimit.Should().BeTrue();
        parent.Limit.Should().Be(250);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenParentIsMissing_ShouldCreateAutoUpdatingParent()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        // Act
        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = new DateOnly(2026, 1, 1),
                Items = [new BudgetImportItemRequest { Category = "Paycheck", Limit = 200 }],
            }
        );

        // Assert
        var parent = helper.UserDataContext.Budgets.Single(b =>
            b.Category == AutoUpdateParentCategory
        );
        parent.AutoUpdateLimit.Should().BeTrue();
        parent.Limit.Should().Be(200);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenParentAutoUpdates_ShouldMatchImportedChildren()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var month = new DateOnly(2026, 1, 1);

        var parent = AddBudget(helper, AutoUpdateParentCategory, 500, month, true);
        AddBudget(helper, "Paycheck", 500, month);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = month,
                Items = [new BudgetImportItemRequest { Category = "Paycheck", Limit = 200 }],
            }
        );

        // Assert
        parent.Limit.Should().Be(200);
    }

    private const string RolloverParentCategory = "Food & Dining";

    private static Budget AddParentBudget(
        TestHelper helper,
        DateOnly month,
        decimal limit,
        DateOnly? rolloverStartMonth = null
    )
    {
        var budget = new Budget
        {
            ID = Guid.NewGuid(),
            Category = RolloverParentCategory,
            Limit = limit,
            RolloverStartMonth = rolloverStartMonth,
            Month = month,
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.Budgets.Add(budget);
        return budget;
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenOnlyChildrenRollOver_ParentShouldSumChildRollovers()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddParentBudget(helper, january, 1000);
        AddParentBudget(helper, february, 1000);
        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400, rolloverStartMonth: january);
        AddSpend(helper, accountId, january.AddDays(9), 250);
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, february);

        // Assert
        var parent = readBudgets.Single(b => b.Category == RolloverParentCategory);
        parent.Rollover.Should().Be(150);
        parent.RolloverStartMonth.Should().BeNull();
    }

    [Fact]
    public async Task ReadBudgetsAsync_WhenParentRollsOver_ShouldCarryParentRemainderAcrossChildren()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var accountId = AddAccount(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddParentBudget(helper, january, 1000);
        AddParentBudget(helper, february, 1000, rolloverStartMonth: january);
        AddRolloverBudget(helper, january, 400);
        AddRolloverBudget(helper, february, 400);
        // Spending is recorded under the parent category with a subcategory, which counts towards
        // the parent whether or not that subcategory has its own budget.
        AddSpend(
            helper,
            accountId,
            january.AddDays(9),
            250,
            category: RolloverParentCategory,
            subcategory: RolloverCategory
        );
        AddSpend(
            helper,
            accountId,
            january.AddDays(12),
            300,
            category: RolloverParentCategory,
            subcategory: "Restaurants"
        );
        helper.UserDataContext.SaveChanges();

        // Act
        var readBudgets = await budgetService.ReadBudgetsAsync(helper.demoUser.Id, february);

        // Assert
        var parent = readBudgets.Single(b => b.Category == RolloverParentCategory);
        parent.Rollover.Should().Be(450);
        parent.RolloverStartMonth.Should().Be(january);
        readBudgets.Single(b => b.Category == RolloverCategory).Rollover.Should().Be(0);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenParentHasNoRolloverChildren_ShouldEnableRollover()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        var parentBudget = AddParentBudget(helper, february, 1000);
        AddRolloverBudget(helper, february, 400);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.UpdateBudgetAsync(
            helper.demoUser.Id,
            new BudgetUpdateRequest
            {
                ID = parentBudget.ID,
                Limit = 1000,
                RolloverStartMonth = january,
            }
        );

        // Assert
        parentBudget.RolloverStartMonth.Should().Be(january);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenChildRollsOver_ShouldRejectParentRollover()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        var parentBudget = AddParentBudget(helper, february, 1000);
        AddRolloverBudget(helper, february, 400, rolloverStartMonth: january);
        helper.UserDataContext.SaveChanges();

        // Act
        Func<Task> act = async () =>
            await budgetService.UpdateBudgetAsync(
                helper.demoUser.Id,
                new BudgetUpdateRequest
                {
                    ID = parentBudget.ID,
                    Limit = 1000,
                    RolloverStartMonth = january,
                }
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("BudgetRolloverConflictError");
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenParentRollsOver_ShouldRejectChildRollover()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        AddParentBudget(helper, february, 1000, rolloverStartMonth: january);
        var childBudget = AddRolloverBudget(helper, february, 400);
        helper.UserDataContext.SaveChanges();

        // Act
        Func<Task> act = async () =>
            await budgetService.UpdateBudgetAsync(
                helper.demoUser.Id,
                new BudgetUpdateRequest
                {
                    ID = childBudget.ID,
                    Limit = 400,
                    RolloverStartMonth = january,
                }
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("BudgetRolloverConflictError");
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenChildRolloverOnlyInEarlierMonths_ShouldAllowParentRollover()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var january = new DateOnly(2026, 1, 1);
        var february = new DateOnly(2026, 2, 1);

        // Switching levels starts fresh: the child rolled over in January, but not from February.
        AddRolloverBudget(helper, january, 400, rolloverStartMonth: january);
        AddRolloverBudget(helper, february, 400);
        var parentBudget = AddParentBudget(helper, february, 1000);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.UpdateBudgetAsync(
            helper.demoUser.Id,
            new BudgetUpdateRequest
            {
                ID = parentBudget.ID,
                Limit = 1000,
                RolloverStartMonth = january,
            }
        );

        // Assert
        parentBudget.RolloverStartMonth.Should().Be(january);
    }
    #endregion

    #region UpdateBudgetAsync
    [Fact]
    public async Task UpdateBudgetAsync_WhenValidData_ShouldUpdateBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var existingBudget = new Budget
        {
            ID = Guid.NewGuid(),
            Category = "Paycheck",
            Limit = 1000,
            Month = DateOnly.FromDateTime(DateTime.Today),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.Budgets.Add(existingBudget);
        helper.UserDataContext.SaveChanges();

        var updatedBudget = new BudgetUpdateRequest
        {
            ID = existingBudget.ID,
            Limit = existingBudget.Limit + 100,
        };

        // Act
        await budgetService.UpdateBudgetAsync(helper.demoUser.Id, updatedBudget);

        // Assert
        var updatedBudgetFromDb = helper.UserDataContext.Budgets.Single(b =>
            b.ID == existingBudget.ID
        );
        updatedBudgetFromDb
            .Should()
            .BeEquivalentTo(updatedBudget, options => options.Excluding(b => b.AutoUpdateLimit));
        updatedBudgetFromDb.AutoUpdateLimit.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateBudgetAsync_InvalidBudgetID_ThrowsBudgetNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var budget = budgetFaker.Generate();

        helper.UserDataContext.Budgets.Add(budget);
        helper.UserDataContext.SaveChanges();

        var updatedBudget = new BudgetUpdateRequest
        {
            ID = Guid.NewGuid(),
            Limit = budget.Limit + 100,
        };

        // Act
        Func<Task> act = async () =>
            await budgetService.UpdateBudgetAsync(helper.demoUser.Id, updatedBudget);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("BudgetNotFoundError");
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenUpdatedChildBudgetLargerThanParent_ShouldUpdateParentBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var parentLimit = 1000;

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var parentBudget = budgetFaker.Generate();
        parentBudget.Category = "Income";
        parentBudget.Limit = parentLimit;
        parentBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(parentBudget);

        var childBudget = budgetFaker.Generate();
        childBudget.Category = "Paycheck";
        childBudget.Limit = 200;
        childBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget);

        var otherChildBudgetLimit = 300;

        var otherChildBudget = budgetFaker.Generate();
        otherChildBudget.Category = "Bonus";
        otherChildBudget.Limit = otherChildBudgetLimit;
        otherChildBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(otherChildBudget);
        helper.UserDataContext.SaveChanges();

        var newChildLimit = 3000;
        var budget = new BudgetUpdateRequest { ID = childBudget.ID, Limit = newChildLimit };

        // Act
        await budgetService.UpdateBudgetAsync(helper.demoUser.Id, budget);

        // Assert
        var updatedParentBudget = helper.UserDataContext.Budgets.Single(b =>
            b.Category == parentBudget.Category
        );
        updatedParentBudget.Limit.Should().Be(newChildLimit + otherChildBudgetLimit);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenUpdatedChildBudgetLessThanParent_ShouldNotUpdateParentBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var parentLimit = 1000;

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var parentBudget = budgetFaker.Generate();
        parentBudget.Category = "Income";
        parentBudget.Limit = parentLimit;
        parentBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(parentBudget);

        var childBudget = budgetFaker.Generate();
        childBudget.Category = "Paycheck";
        childBudget.Limit = 200;
        childBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget);
        helper.UserDataContext.SaveChanges();

        var budget = new BudgetUpdateRequest { ID = childBudget.ID, Limit = 100 };

        // Act
        await budgetService.UpdateBudgetAsync(helper.demoUser.Id, budget);

        // Assert
        var updatedParentBudget = helper.UserDataContext.Budgets.Single(b =>
            b.Category == parentBudget.Category
        );
        updatedParentBudget.Limit.Should().Be(parentLimit);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenUpdatedChildHasNoParent_ShouldCreateParentBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);

        var childBudget = budgetFaker.Generate();
        childBudget.Category = "Paycheck";
        childBudget.Limit = 200;
        childBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget);
        helper.UserDataContext.SaveChanges();

        var newBudgetLimit = 3000;
        var budget = new BudgetUpdateRequest { ID = childBudget.ID, Limit = newBudgetLimit };

        // Act
        await budgetService.UpdateBudgetAsync(helper.demoUser.Id, budget);

        // Assert
        helper.UserDataContext.Budgets.Any((b) => b.Category == "Income").Should().BeTrue();
        helper
            .UserDataContext.Budgets.Single((b) => b.Category == "Income")
            .Limit.Should()
            .Be(newBudgetLimit);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenCategoryHasNoResolvedParent_ShouldNotCreateParentBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);

        var childBudget = budgetFaker.Generate();
        childBudget.Category = "Category That Does Not Exist";
        childBudget.Limit = 200;
        childBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget);
        helper.UserDataContext.SaveChanges();

        var budget = new BudgetUpdateRequest { ID = childBudget.ID, Limit = 300 };

        // Act
        await budgetService.UpdateBudgetAsync(helper.demoUser.Id, budget);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(1);
        helper.UserDataContext.Budgets.Should().ContainSingle(b => b.ID == childBudget.ID);
        helper.UserDataContext.Budgets.Should().NotContain(b => b.Category == string.Empty);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenUpdatedParentLessThanChildren_ShouldThrowBudgetUpdateParentLimitError()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var parentBudget = budgetFaker.Generate();
        parentBudget.Category = "Income";
        parentBudget.Limit = 1000;
        parentBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(parentBudget);
        var childBudget = budgetFaker.Generate();

        childBudget.UserID = helper.demoUser.Id;
        childBudget.Category = "Paycheck";
        childBudget.Limit = 200;
        childBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget);
        helper.UserDataContext.SaveChanges();

        var budget = new BudgetUpdateRequest { ID = parentBudget.ID, Limit = 100 };

        // Act
        Func<Task> act = async () =>
            await budgetService.UpdateBudgetAsync(helper.demoUser.Id, budget);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("BudgetUpdateParentLimitError");
    }

    [Fact]
    public async Task UpdateBudgetAsync_WhenChildHasMultipleSiblings_ShouldUpdateParentCorrectly()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var parentBudget = budgetFaker.Generate();
        parentBudget.Category = "Income";
        parentBudget.Limit = 1500;
        parentBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(parentBudget);

        var childBudget1 = budgetFaker.Generate();
        childBudget1.Category = "Paycheck";
        childBudget1.Limit = 1000;
        childBudget1.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget1);

        var childBudget2 = budgetFaker.Generate();
        childBudget2.Category = "Bonus";
        childBudget2.Limit = 500;
        childBudget2.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget2);
        helper.UserDataContext.SaveChanges();

        var updatedBudget = new BudgetUpdateRequest
        {
            ID = childBudget1.ID,
            Limit = childBudget1.Limit + 1000,
        };

        // Act
        await budgetService.UpdateBudgetAsync(helper.demoUser.Id, updatedBudget);

        // Assert
        var updatedParentBudget = helper.UserDataContext.Budgets.Single(b =>
            b.Category == parentBudget.Category
        );
        updatedParentBudget.Limit.Should().Be(2500);
    }

    [Fact]
    public async Task UpdateBudgetAsync_WithNegativeLimit_ShouldUpdateToNegativeLimit()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var existingBudget = new Budget
        {
            ID = Guid.NewGuid(),
            Category = "Auto & Transport",
            Limit = 1000,
            Month = DateOnly.FromDateTime(DateTime.Today),
            UserID = helper.demoUser.Id,
        };

        helper.UserDataContext.Budgets.Add(existingBudget);
        helper.UserDataContext.SaveChanges();

        var updatedBudget = new BudgetUpdateRequest { ID = existingBudget.ID, Limit = -50 };

        // Act
        await budgetService.UpdateBudgetAsync(helper.demoUser.Id, updatedBudget);

        // Assert
        helper.UserDataContext.Budgets.Single().Limit.Should().Be(-50);
    }
    #endregion

    #region DeleteBudgetAsync
    [Fact]
    public async Task DeleteBudgetAsync_WhenValidData_ShouldDeleteBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var budget = budgetFaker.Generate();

        helper.UserDataContext.Budgets.Add(budget);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.DeleteBudgetAsync(helper.demoUser.Id, budget.ID);

        // Assert
        helper.UserDataContext.Budgets.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteBudgetAsync_InvalidBudgetID_ThrowsBudgetNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var budget = budgetFaker.Generate();

        helper.UserDataContext.Budgets.Add(budget);
        helper.UserDataContext.SaveChanges();

        // Act
        Func<Task> act = async () =>
            await budgetService.DeleteBudgetAsync(helper.demoUser.Id, Guid.NewGuid());

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("BudgetNotFoundError");
    }

    [Fact]
    public async Task DeleteBudgetAsync_WhenParentBudgetHasChildren_ShouldDeleteChildren()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var parentBudget = budgetFaker.Generate();
        parentBudget.Category = "Income";
        parentBudget.Limit = 1000;
        parentBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(parentBudget);
        var childBudget = budgetFaker.Generate();
        childBudget.Category = "Paycheck";
        childBudget.Limit = 200;
        childBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget);

        var childBudget2 = budgetFaker.Generate();
        childBudget2.Category = "Paycheck";
        childBudget2.Limit = 200;
        childBudget2.Month = DateOnly.FromDateTime(DateTime.Today.AddMonths(-1));

        helper.UserDataContext.Budgets.Add(childBudget2);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.DeleteBudgetAsync(helper.demoUser.Id, parentBudget.ID);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(1);
    }

    [Fact]
    public async Task DeleteBudgetAsync_WhenDeletingChildWithSiblings_ShouldNotAffectParent()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetFaker = new BudgetFaker(helper.demoUser.Id);
        var parentBudget = budgetFaker.Generate();
        parentBudget.Category = "Income";
        parentBudget.Limit = 1500;
        parentBudget.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(parentBudget);

        var childBudget1 = budgetFaker.Generate();
        childBudget1.Category = "Paycheck";
        childBudget1.Limit = 1000;
        childBudget1.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget1);

        var childBudget2 = budgetFaker.Generate();
        childBudget2.Category = "Bonus";
        childBudget2.Limit = 500;
        childBudget2.Month = DateOnly.FromDateTime(DateTime.Today);

        helper.UserDataContext.Budgets.Add(childBudget2);
        helper.UserDataContext.SaveChanges();

        // Act
        await budgetService.DeleteBudgetAsync(helper.demoUser.Id, childBudget1.ID);

        // Assert
        helper.UserDataContext.Budgets.Should().HaveCount(2);
        helper
            .UserDataContext.Budgets.Should()
            .Contain(b => b.ID == parentBudget.ID && b.Limit == parentBudget.Limit);
        helper.UserDataContext.Budgets.Should().Contain(b => b.ID == childBudget2.ID);
        helper.UserDataContext.Budgets.Should().NotContain(b => b.ID == childBudget1.ID);
    }
    #endregion

    #region ExportBudgetAsync
    [Fact]
    public async Task ExportBudgetAsync_WhenCalled_ShouldExportHierarchyAndRollover()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var month = new DateOnly(2026, 10, 1);

        // Add parent and child categories with an icon
        helper.UserDataContext.TransactionCategories.Add(
            new Category
            {
                Value = "Food",
                Parent = string.Empty,
                CategoryType = TransactionCategoryTypes.Expense,
                UserID = helper.demoUser.Id,
            }
        );
        helper.UserDataContext.TransactionCategories.Add(
            new Category
            {
                Value = "Groceries",
                Parent = "Food",
                CategoryType = TransactionCategoryTypes.Expense,
                UserID = helper.demoUser.Id,
            }
        );
        helper.UserDataContext.TransactionCategoryIcons.Add(
            new CategoryIcon
            {
                Category = "Groceries",
                Icon = "🛒",
                UserID = helper.demoUser.Id,
            }
        );

        helper.UserDataContext.Budgets.Add(
            new Budget
            {
                Category = "Food",
                Limit = 800,
                Month = month,
                UserID = helper.demoUser.Id,
            }
        );
        helper.UserDataContext.Budgets.Add(
            new Budget
            {
                Category = "Groceries",
                Limit = 600,
                Month = month,
                RolloverStartMonth = new DateOnly(2026, 1, 1),
                UserID = helper.demoUser.Id,
            }
        );
        helper.UserDataContext.SaveChanges();

        // Act
        var export = await budgetService.ExportBudgetAsync(helper.demoUser.Id, month);

        // Assert
        export.Should().NotBeNull();
        export
            .Categories.Should()
            .Contain(c => c.Name.Equals("Food", StringComparison.OrdinalIgnoreCase));

        var parent = export.Categories.First(c =>
            c.Name.Equals("Food", StringComparison.OrdinalIgnoreCase)
        );
        parent
            .Subcategories.Should()
            .Contain(c => c.Name.Equals("Groceries", StringComparison.OrdinalIgnoreCase));

        var child = parent.Subcategories.First(c =>
            c.Name.Equals("Groceries", StringComparison.OrdinalIgnoreCase)
        );
        child.Limit.Should().Be(600);
        child.RolloverEnabled.Should().BeTrue();
        child.Icon.Should().Be("🛒");
    }
    #endregion

    #region ImportBudgetAsync
    [Fact]
    public async Task ImportBudgetAsync_WhenCalledWithNewCategories_ShouldCreateCategoriesAndBudgets()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var targetMonth = new DateOnly(2026, 11, 1);

        var request = new BudgetImportRequest
        {
            Month = targetMonth,
            OverwriteExisting = true,
            NewCategories =
            [
                new BudgetImportCategoryCreateRequest
                {
                    Name = "CustomHobbies",
                    CategoryType = TransactionCategoryTypes.Expense,
                    Icon = "🎨",
                },
            ],
            Items =
            [
                new BudgetImportItemRequest
                {
                    Category = "CustomHobbies",
                    Limit = 1200,
                    RolloverEnabled = true,
                },
            ],
        };

        // Act
        await budgetService.ImportBudgetAsync(helper.demoUser.Id, request);

        // Assert
        helper
            .UserDataContext.TransactionCategories.Should()
            .Contain(c => c.Value == "CustomHobbies");
        helper
            .UserDataContext.TransactionCategoryIcons.Should()
            .Contain(i => i.Category == "CustomHobbies" && i.Icon == "🎨");

        var createdBudget = helper.UserDataContext.Budgets.FirstOrDefault(b =>
            b.Category == "CustomHobbies" && b.Month == targetMonth
        );
        createdBudget.Should().NotBeNull();
        createdBudget!.Limit.Should().Be(1200);
        createdBudget.RolloverStartMonth.Should().Be(targetMonth);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenItemsContainNull_ShouldRejectBeforeSavingCategories()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var request = new BudgetImportRequest
        {
            Month = new DateOnly(2026, 11, 1),
            NewCategories =
            [
                new BudgetImportCategoryCreateRequest
                {
                    Name = "UnsavedCategory",
                    CategoryType = TransactionCategoryTypes.Expense,
                },
            ],
            Items = [null!],
        };

        var act = () => budgetService.ImportBudgetAsync(helper.demoUser.Id, request);

        await act.Should().ThrowAsync<BudgetBoardServiceException>();
        helper
            .UserDataContext.TransactionCategories.Should()
            .NotContain(category => category.Value == "UnsavedCategory");
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenNewCategoriesContainNull_ShouldRejectRequest()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var request = new BudgetImportRequest
        {
            Month = new DateOnly(2026, 11, 1),
            NewCategories = [null!],
            Items = [],
        };

        var act = () => budgetService.ImportBudgetAsync(helper.demoUser.Id, request);

        await act.Should().ThrowAsync<BudgetBoardServiceException>();
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenItemCategoryIsUnknown_ShouldRejectBeforeSavingCategories()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var request = new BudgetImportRequest
        {
            Month = new DateOnly(2026, 11, 1),
            NewCategories =
            [
                new BudgetImportCategoryCreateRequest
                {
                    Name = "ValidNewCategory",
                    CategoryType = TransactionCategoryTypes.Expense,
                },
            ],
            Items = [new BudgetImportItemRequest { Category = "UnknownCategory", Limit = 100 }],
        };

        var act = () => budgetService.ImportBudgetAsync(helper.demoUser.Id, request);

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("BudgetCreateCategoryNotFoundError [UnknownCategory]");
        helper
            .UserDataContext.TransactionCategories.Should()
            .NotContain(category => category.Value == "ValidNewCategory");
        helper
            .UserDataContext.Budgets.Should()
            .NotContain(budget => budget.Category == "UnknownCategory");
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenRolloverAlreadyActive_ShouldPreserveRolloverStartMonth()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var priorMonth = new DateOnly(2026, 1, 1);
        var targetMonth = new DateOnly(2026, 11, 1);

        helper.UserDataContext.Budgets.Add(
            new Budget
            {
                Category = "Utilities",
                Limit = 200,
                Month = priorMonth,
                RolloverStartMonth = priorMonth,
                UserID = helper.demoUser.Id,
            }
        );
        helper.UserDataContext.SaveChanges();

        var request = new BudgetImportRequest
        {
            Month = targetMonth,
            OverwriteExisting = true,
            Items =
            [
                new BudgetImportItemRequest
                {
                    Category = "Utilities",
                    Limit = 250,
                    RolloverEnabled = true,
                },
            ],
        };

        // Act
        await budgetService.ImportBudgetAsync(helper.demoUser.Id, request);

        // Assert
        var importedBudget = helper.UserDataContext.Budgets.FirstOrDefault(b =>
            b.Category == "Utilities" && b.Month == targetMonth
        );
        importedBudget.Should().NotBeNull();
        importedBudget!.Limit.Should().Be(250);
        // Preserves earlier start month (priorMonth)
        importedBudget.RolloverStartMonth.Should().Be(priorMonth);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenExistingCategoryHasIconInImport_ShouldSetOrUpdateIcon()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var targetMonth = new DateOnly(2026, 11, 1);

        // Pre-existing icon on Utilities
        helper.UserDataContext.TransactionCategoryIcons.Add(
            new CategoryIcon
            {
                Category = "Utilities",
                Icon = "💡",
                UserID = helper.demoUser.Id,
            }
        );
        await helper.UserDataContext.SaveChangesAsync();

        var request = new BudgetImportRequest
        {
            Month = targetMonth,
            OverwriteExisting = true,
            Items =
            [
                new BudgetImportItemRequest
                {
                    Category = "Utilities",
                    Limit = 300,
                    Icon = "⚡",
                },
                new BudgetImportItemRequest
                {
                    Category = "Auto & Transport",
                    Limit = 400,
                    Icon = "🚗",
                },
            ],
        };

        // Act
        await budgetService.ImportBudgetAsync(helper.demoUser.Id, request);

        // Assert: Utilities icon updated to ⚡ and Auto & Transport icon added as 🚗
        helper
            .UserDataContext.TransactionCategoryIcons.Should()
            .Contain(i => i.Category == "Utilities" && i.Icon == "⚡");

        helper
            .UserDataContext.TransactionCategoryIcons.Should()
            .Contain(i => i.Category == "Auto & Transport" && i.Icon == "🚗");
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenImportingHierarchicalBudgets_ShouldNotDoubleCountChildLimitsForParent()
    {
        // Arrange: User has Income parent (default category) with children Interest Income and Paycheck
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var targetMonth = new DateOnly(2026, 11, 1);

        var request = new BudgetImportRequest
        {
            Month = targetMonth,
            OverwriteExisting = true,
            Items =
            [
                new BudgetImportItemRequest { Category = "Income", Limit = 4050 },
                new BudgetImportItemRequest { Category = "Interest Income", Limit = 50 },
                new BudgetImportItemRequest { Category = "Paycheck", Limit = 3700 },
            ],
        };

        // Act
        await budgetService.ImportBudgetAsync(helper.demoUser.Id, request);

        // Assert: Children sum is 3750 (50 + 3700). Parent limit was 4050 in request.
        // It should NOT be inflated to 7500 (which occurred when children were added twice).
        var parentBudget = helper.UserDataContext.Budgets.FirstOrDefault(b =>
            b.Category == "Income" && b.Month == targetMonth
        );
        parentBudget.Should().NotBeNull();
        parentBudget!.Limit.Should().Be(4050);

        var interestBudget = helper.UserDataContext.Budgets.FirstOrDefault(b =>
            b.Category == "Interest Income" && b.Month == targetMonth
        );
        interestBudget.Should().NotBeNull();
        interestBudget!.Limit.Should().Be(50);

        var paycheckBudget = helper.UserDataContext.Budgets.FirstOrDefault(b =>
            b.Category == "Paycheck" && b.Month == targetMonth
        );
        paycheckBudget.Should().NotBeNull();
        paycheckBudget!.Limit.Should().Be(3700);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenNotOverwriting_ShouldPreserveExistingParentLimit()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var targetMonth = new DateOnly(2026, 11, 1);
        helper.UserDataContext.Budgets.AddRange(
            new Budget
            {
                Category = "Income",
                Limit = 100,
                Month = targetMonth,
                UserID = helper.demoUser.Id,
            },
            new Budget
            {
                Category = "Paycheck",
                Limit = 75,
                Month = targetMonth,
                UserID = helper.demoUser.Id,
            }
        );
        await helper.UserDataContext.SaveChangesAsync();

        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = targetMonth,
                OverwriteExisting = false,
                Items = [new BudgetImportItemRequest { Category = "Bonus", Limit = 75 }],
            }
        );

        helper
            .UserDataContext.Budgets.Single(b => b.Category == "Income" && b.Month == targetMonth)
            .Limit.Should()
            .Be(100);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenNotOverwritingAndParentIsMissing_ShouldCreateParentBudget()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var targetMonth = new DateOnly(2026, 11, 1);

        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = targetMonth,
                OverwriteExisting = false,
                Items = [new BudgetImportItemRequest { Category = "Paycheck", Limit = 200 }],
            }
        );

        helper
            .UserDataContext.Budgets.Single(b => b.Category == "Income" && b.Month == targetMonth)
            .Limit.Should()
            .Be(200);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenNewCategoryHasNonexistentParent_ShouldThrowParentNotFoundError()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var targetMonth = new DateOnly(2026, 11, 1);
        var request = new BudgetImportRequest
        {
            Month = targetMonth,
            OverwriteExisting = true,
            NewCategories =
            [
                new BudgetImportCategoryCreateRequest
                {
                    Name = "OrphanChild",
                    Parent = "NonExistentParentCategory",
                    CategoryType = TransactionCategoryTypes.Expense,
                },
            ],
            Items = [],
        };

        // Act & Assert
        var act = () => budgetService.ImportBudgetAsync(helper.demoUser.Id, request);
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("TransactionCategoryParentNotFoundError");
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenNewCategoryHasValidParent_ShouldInheritParentCategoryType()
    {
        // Arrange
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        var targetMonth = new DateOnly(2026, 11, 1);
        var request = new BudgetImportRequest
        {
            Month = targetMonth,
            OverwriteExisting = true,
            NewCategories =
            [
                new BudgetImportCategoryCreateRequest
                {
                    Name = "CustomChildIncome",
                    Parent = "Income", // "Income" is built-in with CategoryType = Income
                    CategoryType = TransactionCategoryTypes.Expense, // Template says Expense, should be overridden by parent
                },
            ],
            Items = [],
        };

        // Act
        await budgetService.ImportBudgetAsync(helper.demoUser.Id, request);

        // Assert
        var createdCategory = helper.UserDataContext.TransactionCategories.FirstOrDefault(c =>
            c.Value == "CustomChildIncome"
        );
        createdCategory.Should().NotBeNull();
        createdCategory!.Parent.Should().Be("Income");
        createdCategory.CategoryType.Should().Be(TransactionCategoryTypes.Income);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenNewCategoryParentIsSubcategory_ShouldRejectIt()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        helper.UserDataContext.TransactionCategories.Add(
            new Category
            {
                Value = "ExistingParent",
                Parent = string.Empty,
                CategoryType = TransactionCategoryTypes.Expense,
                UserID = helper.demoUser.Id,
            }
        );
        helper.UserDataContext.TransactionCategories.Add(
            new Category
            {
                Value = "ExistingChild",
                Parent = "ExistingParent",
                CategoryType = TransactionCategoryTypes.Expense,
                UserID = helper.demoUser.Id,
            }
        );
        await helper.UserDataContext.SaveChangesAsync();

        var request = new BudgetImportRequest
        {
            Month = new DateOnly(2026, 11, 1),
            NewCategories =
            [
                new BudgetImportCategoryCreateRequest
                {
                    Name = "NestedChild",
                    Parent = "ExistingChild",
                    CategoryType = TransactionCategoryTypes.Expense,
                },
            ],
            Items = [],
        };

        var act = () => budgetService.ImportBudgetAsync(helper.demoUser.Id, request);
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("TransactionCategoryParentNotFoundError");
        helper
            .UserDataContext.TransactionCategories.Should()
            .NotContain(category => category.Value == "NestedChild");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImportBudgetAsync_WhenCreatingTargetBudgetWithoutOverwrite_ShouldNotUpdateLaterMonths(
        bool rolloverEnabled
    )
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var targetMonth = new DateOnly(2026, 11, 1);
        var futureMonth = new DateOnly(2026, 12, 1);
        var originalRolloverStartMonth = rolloverEnabled ? (DateOnly?)null : targetMonth;
        var futureBudget = new Budget
        {
            Category = "Utilities",
            Limit = 200,
            Month = futureMonth,
            RolloverStartMonth = originalRolloverStartMonth,
            UserID = helper.demoUser.Id,
        };
        helper.UserDataContext.Budgets.Add(futureBudget);
        await helper.UserDataContext.SaveChangesAsync();

        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = targetMonth,
                OverwriteExisting = false,
                Items =
                [
                    new BudgetImportItemRequest
                    {
                        Category = "Utilities",
                        Limit = 250,
                        RolloverEnabled = rolloverEnabled,
                    },
                ],
            }
        );

        futureBudget.RolloverStartMonth.Should().Be(originalRolloverStartMonth);
        helper
            .UserDataContext.Budgets.Single(b =>
                b.Category == "Utilities" && b.Month == targetMonth
            )
            .RolloverStartMonth.Should()
            .Be(rolloverEnabled ? targetMonth : null);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenOverwritingRollover_ShouldUpdateLaterMonths()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var targetMonth = new DateOnly(2026, 11, 1);
        var futureMonth = new DateOnly(2026, 12, 1);
        helper.UserDataContext.Budgets.AddRange(
            new Budget
            {
                Category = "Utilities",
                Limit = 200,
                Month = targetMonth,
                RolloverStartMonth = new DateOnly(2026, 1, 1),
                UserID = helper.demoUser.Id,
            },
            new Budget
            {
                Category = "Utilities",
                Limit = 200,
                Month = futureMonth,
                RolloverStartMonth = new DateOnly(2026, 1, 1),
                UserID = helper.demoUser.Id,
            }
        );
        await helper.UserDataContext.SaveChangesAsync();

        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = targetMonth,
                OverwriteExisting = true,
                Items =
                [
                    new BudgetImportItemRequest
                    {
                        Category = "Utilities",
                        Limit = 250,
                        RolloverEnabled = false,
                    },
                ],
            }
        );

        helper
            .UserDataContext.Budgets.Where(b => b.Category == "Utilities" && b.Month >= targetMonth)
            .Should()
            .OnlyContain(b => b.RolloverStartMonth == null);
    }
    #endregion

    #region Remaining export and import paths
    [Fact]
    public async Task ExportBudgetAsync_WhenOnlyChildIsBudgetedAndACategoryIsGone_ExportsBoth()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var month = new DateOnly(2026, 10, 1);
        AddBudget(helper, "Paycheck", 200, month);
        AddBudget(helper, "Deleted category", 75, month);
        helper.UserDataContext.SaveChanges();

        var export = await budgetService.ExportBudgetAsync(helper.demoUser.Id, month);

        var parent = export.Categories.Single(c => c.Name == AutoUpdateParentCategory);
        parent.Limit.Should().Be(200);
        parent.RolloverEnabled.Should().BeFalse();
        var orphan = export.Categories.Single(c => c.Name == "Deleted category");
        orphan.Limit.Should().Be(75);
        orphan.CategoryType.Should().Be(TransactionCategoryTypes.Expense);
        orphan.Icon.Should().BeEmpty();
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenNewCategoriesAreBlankSelfParentedOrHaveLongIcons_Normalizes()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);

        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = new DateOnly(2026, 1, 1),
                NewCategories =
                [
                    new BudgetImportCategoryCreateRequest { Name = " " },
                    new BudgetImportCategoryCreateRequest
                    {
                        Name = "Stamp collecting",
                        Parent = "stamp collecting",
                        Icon = new string('a', CategoryIcon.MaxIconLength + 1),
                    },
                ],
                Items = [new BudgetImportItemRequest { Category = "Stamp collecting", Limit = 50 }],
            }
        );

        var category = helper.UserDataContext.TransactionCategories.Single();
        category.Value.Should().Be("Stamp collecting");
        category.Parent.Should().BeEmpty();
        helper
            .UserDataContext.TransactionCategoryIcons.Single()
            .Icon.Should()
            .HaveLength(CategoryIcon.MaxIconLength);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenCreatingAMonthBeforeExistingBudgets_CarriesRolloverForward()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var month = new DateOnly(2026, 1, 1);
        var later = AddBudget(helper, "Utilities", 100, month.AddMonths(1));
        helper.UserDataContext.SaveChanges();

        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = month,
                Items =
                [
                    new BudgetImportItemRequest
                    {
                        Category = "Utilities",
                        Limit = 80,
                        RolloverEnabled = true,
                    },
                ],
            }
        );

        later.RolloverStartMonth.Should().Be(month);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenChildrenExceedTheExistingParent_RaisesTheParentLimit()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var month = new DateOnly(2026, 1, 1);
        var parent = AddBudget(helper, AutoUpdateParentCategory, 100, month);
        helper.UserDataContext.SaveChanges();

        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = month,
                Items = [new BudgetImportItemRequest { Category = "Paycheck", Limit = 300 }],
            }
        );

        parent.Limit.Should().Be(300);
    }

    [Fact]
    public async Task ImportBudgetAsync_WhenNotOverwriting_KeepsWhatAlreadyExists()
    {
        var helper = new TestHelper();
        var budgetService = CreateBudgetService(helper);
        var month = new DateOnly(2026, 1, 1);
        var existing = AddBudget(helper, "Utilities", 100, month);
        helper.UserDataContext.SaveChanges();

        await budgetService.ImportBudgetAsync(
            helper.demoUser.Id,
            new BudgetImportRequest
            {
                Month = month,
                OverwriteExisting = false,
                NewCategories = [new BudgetImportCategoryCreateRequest { Name = "Utilities" }],
                Items = [new BudgetImportItemRequest { Category = "Utilities", Limit = 80 }],
            }
        );

        existing.Limit.Should().Be(100);
        helper.UserDataContext.TransactionCategories.Should().BeEmpty();
    }
    #endregion
}
