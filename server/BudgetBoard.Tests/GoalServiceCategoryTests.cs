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
public class GoalServiceCategoryTests
{
    private static readonly DateOnly Today = new(2026, 6, 15);

    #region CreateGoalAsync
    [Fact]
    public async Task CreateGoalAsync_WithCategoryName_ShouldCreateGoalsChildCategoryAndLinkIt()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));

        // Assert
        var goal = helper.UserDataContext.Goals.Single();
        var category = helper.UserDataContext.TransactionCategories.Single();
        category.Value.Should().Be("Trip");
        category.Parent.Should().Be("Goals");
        category.CategoryType.Should().Be(TransactionCategoryTypes.Expense);
        goal.CategoryID.Should().Be(category.ID);
        goal.InitialAmount.Should().Be(0);
    }

    [Fact]
    public async Task CreateGoalAsync_WithCategory_ShouldNotRequireAccounts()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);

        // Act
        Func<Task> act = async () =>
            await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));

        // Assert
        await act.Should().NotThrowAsync();
        helper.UserDataContext.Goals.Single().Accounts.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateGoalAsync_WhenCategoryNameIsTaken_ShouldAddGoalSuffix()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);

        // Act
        // "Travel" is a built-in category.
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Travel"));
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Travel"));

        // Assert
        helper
            .UserDataContext.TransactionCategories.Select(c => c.Value)
            .Should()
            .BeEquivalentTo(["Travel Goal", "Travel Goal 2"]);
    }

    [Fact]
    public async Task CreateGoalAsync_WhenBuiltInCategoriesDisabled_ShouldCreateCustomGoalsParent()
    {
        // Arrange
        var helper = new TestHelper();
        var userSettings = new UserSettingsFaker(helper.demoUser.Id).Generate();
        userSettings.DisableBuiltInTransactionCategories = true;
        helper.UserDataContext.UserSettings.Add(userSettings);
        helper.UserDataContext.SaveChanges();
        var (goalService, _) = CreateServices(helper);

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));

        // Assert
        var categories = helper.UserDataContext.TransactionCategories.ToList();
        categories.Should().ContainSingle(c => c.Value == "Goals" && c.Parent == "");
        categories.Should().ContainSingle(c => c.Value == "Trip" && c.Parent == "Goals");
    }

    [Fact]
    public async Task CreateGoalAsync_WhenPayoffGoalHasCategory_ShouldThrowAndNotCreateCategory()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var request = CreateRequest("Loan");
        request.Amount = 0;

        // Act
        Func<Task> act = async () =>
            await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalCategoryNotSupportedError");
        helper.UserDataContext.TransactionCategories.Should().BeEmpty();
        helper.UserDataContext.Goals.Should().BeEmpty();
    }
    #endregion

    #region ReadGoalsAsync
    [Fact]
    public async Task ReadGoalsAsync_WithCategory_ShouldCountCategoryOutflowsAsProgress()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip", 1000));

        var checking = AddAccount(helper);
        var hidden = AddAccount(helper);
        hidden.HideTransactions = true;

        // Money moved out of checking for the goal, in an earlier month (matched case-insensitively).
        AddTransaction(helper, checking, -100, Today.AddMonths(-1), "Goals", "trip");
        // A split part this month.
        AddTransaction(helper, checking, -50, Today, "Goals", "Trip");
        // Money coming back reduces the progress.
        AddTransaction(helper, checking, 30, Today, "Goals", "Trip");
        // Deleted, hidden, future and parent-only transactions do not count.
        AddTransaction(helper, checking, -1000, Today, "Goals", "Trip").Deleted = DateTime.Now;
        AddTransaction(helper, hidden, -1000, Today, "Goals", "Trip");
        AddTransaction(helper, checking, -1000, Today.AddDays(1), "Goals", "Trip");
        AddTransaction(helper, checking, -1000, Today, "Goals", null);
        helper.UserDataContext.SaveChanges();

        // Act
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id, false)).Single();

        // Assert
        goal.Category.Should().Be("Trip");
        goal.CurrentAmount.Should().Be(120);
        goal.PercentComplete.Should().Be(12);
        goal.MonthlyContributionProgress.Should().Be(20);
    }

    [Fact]
    public async Task ReadGoalsAsync_WithoutCategory_ShouldStillUseAccountBalances()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var account = AddAccount(helper);
        account.Balances.Add(
            new Balance
            {
                Amount = 400,
                Date = Today,
                AccountID = account.ID,
            }
        );
        AddTransaction(helper, account, -300, Today, "Goals", "Trip");
        helper.UserDataContext.SaveChanges();

        var request = CreateRequest("Trip", 1000);
        request.CategoryName = null;
        request.AccountIds = [account.ID];
        request.ApplyExistingBalanceTowardsGoal = true;
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        // Act
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id, false)).Single();

        // Assert
        helper.UserDataContext.TransactionCategories.Should().BeEmpty();
        goal.CategoryID.Should().BeNull();
        goal.CurrentAmount.Should().Be(400);
        goal.PercentComplete.Should().Be(40);
    }
    #endregion

    #region UpdateGoalAsync
    [Fact]
    public async Task UpdateGoalAsync_WhenRenamed_ShouldRenameCategoryEverywhere()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goal = helper.UserDataContext.Goals.Single();

        var transaction = AddTransaction(helper, AddAccount(helper), -50, Today, "Goals", "Trip");
        var budget = AddBudget(helper, "Trip", 100);
        var rule = AddRuleSettingCategory(helper, "Trip");
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goal.ID, Name = "Europe" }
        );

        // Assert
        goal.Name.Should().Be("Europe");
        helper.UserDataContext.TransactionCategories.Single().Value.Should().Be("Europe");
        transaction.Subcategory.Should().Be("Europe");
        budget.Category.Should().Be("Europe");
        rule.Actions.Single().Value.Should().Be("Europe");
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenRenamedToTakenName_ShouldAddGoalSuffix()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goal = helper.UserDataContext.Goals.Single();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goal.ID, Name = "Travel" }
        );

        // Assert
        goal.Name.Should().Be("Travel");
        helper.UserDataContext.TransactionCategories.Single().Value.Should().Be("Travel Goal");
    }
    #endregion

    #region DeleteGoalAsync
    [Fact]
    public async Task DeleteGoalAsync_WithCategory_ShouldRemoveCategoryAndKeepHistoryInParent()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goal = helper.UserDataContext.Goals.Single();

        var account = AddAccount(helper);
        var childTransaction = AddTransaction(helper, account, -50, Today, "Goals", "Trip");
        var otherTransaction = AddTransaction(helper, account, -20, Today, "Travel", "Hotel");
        AddBudget(helper, "Trip", 100);
        AddBudget(helper, "Trip", 100, Today.AddMonths(-1));
        var rule = AddRuleSettingCategory(helper, "Trip");
        helper.UserDataContext.TransactionCategoryIcons.Add(
            new CategoryIcon
            {
                Category = "Trip",
                Icon = "x",
                UserID = helper.demoUser.Id,
            }
        );
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.DeleteGoalAsync(helper.demoUser.Id, goal.ID);

        // Assert
        helper.UserDataContext.Goals.Should().BeEmpty();
        helper.UserDataContext.TransactionCategories.Should().BeEmpty();
        helper.UserDataContext.Budgets.Should().NotContain(b => b.Category == "Trip");
        helper.UserDataContext.TransactionCategoryIcons.Should().BeEmpty();
        childTransaction.Category.Should().Be("Goals");
        childTransaction.Subcategory.Should().BeNull();
        otherTransaction.Category.Should().Be("Travel");
        otherTransaction.Subcategory.Should().Be("Hotel");
        rule.Actions.Single().Value.Should().Be("Goals");
    }

    [Fact]
    public async Task DeleteTransactionCategoryAsync_WhenCategoryBelongsToGoal_ShouldThrow()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, categoryService) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var category = helper.UserDataContext.TransactionCategories.Single();

        // Act
        Func<Task> act = async () =>
            await categoryService.DeleteTransactionCategoryAsync(helper.demoUser.Id, category.ID);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("TransactionCategoryLinkedToGoalError");
        helper.UserDataContext.TransactionCategories.Should().ContainSingle();
        helper.UserDataContext.Goals.Should().ContainSingle();
    }

    [Fact]
    public async Task DeleteTransactionCategoryAsync_WhenChildBelongsToGoal_ShouldThrow()
    {
        // Arrange
        var helper = new TestHelper();
        var userSettings = new UserSettingsFaker(helper.demoUser.Id).Generate();
        userSettings.DisableBuiltInTransactionCategories = true;
        helper.UserDataContext.UserSettings.Add(userSettings);
        helper.UserDataContext.SaveChanges();
        var (goalService, categoryService) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goalsParent = helper.UserDataContext.TransactionCategories.Single(c =>
            c.Value == "Goals"
        );

        // Act
        Func<Task> act = async () =>
            await categoryService.DeleteTransactionCategoryAsync(
                helper.demoUser.Id,
                goalsParent.ID
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("TransactionCategoryLinkedToGoalError");
        helper.UserDataContext.TransactionCategories.Should().HaveCount(2);
    }
    #endregion

    [Fact]
    public async Task DeleteGoalAsync_OnRelationalDatabase_ShouldDeleteGoalAndCategoryTogether()
    {
        // Arrange
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new UserDataContext(options);
        await context.Database.EnsureCreatedAsync();

        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var categoryService = new TransactionCategoryService(
            Mock.Of<ILogger<ITransactionCategoryService>>(),
            context,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(np => np.Today).Returns(Today);
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            context,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            categoryService,
            Mock.Of<IBudgetService>()
        );
        await goalService.CreateGoalAsync(user.Id, CreateRequest("Trip"));
        var goal = await context.Goals.SingleAsync();
        var category = await context.TransactionCategories.SingleAsync();

        // The database refuses to delete a category that a goal still uses.
        await using (var otherContext = new UserDataContext(options))
        {
            otherContext.TransactionCategories.Remove(
                await otherContext.TransactionCategories.SingleAsync()
            );
            Func<Task> deleteLinkedCategory = async () => await otherContext.SaveChangesAsync();
            await deleteLinkedCategory.Should().ThrowAsync<DbUpdateException>();
        }

        // Act
        await goalService.DeleteGoalAsync(user.Id, goal.ID);

        // Assert
        await using var verifyContext = new UserDataContext(options);
        (await verifyContext.Goals.AnyAsync()).Should().BeFalse();
        (await verifyContext.TransactionCategories.AnyAsync(c => c.ID == category.ID))
            .Should()
            .BeFalse();
    }

    #region CompleteEligibleGoalsAsync
    [Fact]
    public async Task CompleteEligibleGoalsAsync_WhenCategoryReachesTarget_ShouldCompleteGoal()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip", 100));
        AddTransaction(helper, AddAccount(helper), -100, Today, "Goals", "Trip");
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.CompleteEligibleGoalsAsync(helper.demoUser.Id);

        // Assert
        helper.UserDataContext.Goals.Single().Completed.Should().Be(Today);
        helper.UserDataContext.TransactionCategories.Should().ContainSingle();
    }

    [Fact]
    public async Task DeleteGoalAsync_WhenCategoryHasSubcategories_ShouldMoveThemToParentAndKeepTheirTransactions()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goal = helper.UserDataContext.Goals.Single();
        var child = AddCategory(helper, "Flights", "Trip");
        var account = AddAccount(helper);
        var childTransaction = AddTransaction(helper, account, -50, Today, "Trip", "Flights");
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.DeleteGoalAsync(helper.demoUser.Id, goal.ID);

        // Assert
        child.Parent.Should().Be("Goals");
        childTransaction.Category.Should().Be("Goals");
        childTransaction.Subcategory.Should().Be("Flights");
    }

    [Fact]
    public async Task ClearBuiltInTransactionCategoryReferencesAsync_WithGoalCategory_ShouldKeepGoalTransactionsInTheCategory()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, categoryService) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var account = AddAccount(helper);
        var goalTransaction = AddTransaction(helper, account, -50, Today, "Goals", "Trip");
        var otherTransaction = AddTransaction(helper, account, -20, Today, "Travel", "Hotel");
        helper.UserDataContext.SaveChanges();

        // Act
        await categoryService.ClearBuiltInTransactionCategoryReferencesAsync(helper.demoUser.Id);

        // Assert
        goalTransaction.Category.Should().Be("Trip");
        goalTransaction.Subcategory.Should().BeNull();
        otherTransaction.Category.Should().BeNull();
        otherTransaction.Subcategory.Should().BeNull();
    }
    #endregion

    #region Goal budgets
    [Fact]
    public async Task CreateGoalAsync_WithCategory_ShouldBudgetMonthlyContributionForCurrentMonth()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));

        // Assert
        var budgets = helper.UserDataContext.Budgets.ToList();
        budgets.Should().HaveCount(2);
        budgets.Should().OnlyContain(b => b.Month == CurrentMonth);
        budgets.Single(b => b.Category == "Trip").Limit.Should().Be(100);
        budgets.Single(b => b.Category == "Goals").Limit.Should().Be(100);
    }

    [Fact]
    public async Task CreateGoalAsync_WhenGoalBudgetsExceedParent_ShouldRaiseParentToTheirSum()
    {
        // Arrange
        var helper = new TestHelper();
        var parentBudget = AddBudget(helper, "Goals", 50);
        helper.UserDataContext.SaveChanges();
        var (goalService, _) = CreateServices(helper);

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));

        // Assert
        parentBudget.Limit.Should().Be(100);
        helper.UserDataContext.Budgets.Single(b => b.Category == "Trip").Limit.Should().Be(100);
    }

    [Fact]
    public async Task CreateGoalAsync_WhenParentCoversGoalBudgets_ShouldLeaveParentAlone()
    {
        // Arrange
        var helper = new TestHelper();
        var parentBudget = AddBudget(helper, "Goals", 1000);
        helper.UserDataContext.SaveChanges();
        var (goalService, _) = CreateServices(helper);

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));

        // Assert
        parentBudget.Limit.Should().Be(1000);
    }

    [Fact]
    public async Task CreateGoalAsync_WithCompleteDate_ShouldBudgetEstimatedContribution()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var request = CreateRequest("Trip", 1200);
        request.MonthlyContribution = null;
        request.CompleteDate = Today.AddMonths(12);

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        // Assert
        helper.UserDataContext.Budgets.Single(b => b.Category == "Trip").Limit.Should().Be(100);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenMonthlyContributionChanges_ShouldOnlyUpdateCurrentMonthBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goal = helper.UserDataContext.Goals.Single();
        var lastMonthBudget = AddBudget(helper, "Trip", 100, CurrentMonth.AddMonths(-1));
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest
            {
                ID = goal.ID,
                MonthlyContribution = new OptionalField<decimal?>(250),
            }
        );

        // Assert
        var budgets = helper.UserDataContext.Budgets.Where(b => b.Month == CurrentMonth).ToList();
        budgets.Single(b => b.Category == "Trip").Limit.Should().Be(250);
        budgets.Single(b => b.Category == "Goals").Limit.Should().Be(250);
        lastMonthBudget.Limit.Should().Be(100);
    }

    [Fact]
    public async Task DeleteGoalAsync_WithCategory_ShouldRemoveGoalBudgetsAndKeepParentLimit()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        AddCategory(helper, "Wedding", "Goals");
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goal = helper.UserDataContext.Goals.Single();

        var otherChildBudget = AddBudget(helper, "Wedding", 200);
        var parentBudget = helper.UserDataContext.Budgets.Single(b => b.Category == "Goals");
        parentBudget.Limit = 300;
        AddBudget(helper, "Trip", 100, CurrentMonth.AddMonths(-1));
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.DeleteGoalAsync(helper.demoUser.Id, goal.ID);

        // Assert
        helper.UserDataContext.Budgets.Should().NotContain(b => b.Category == "Trip");
        parentBudget.Limit.Should().Be(300);
        otherChildBudget.Limit.Should().Be(200);
    }
    #endregion

    private static readonly DateOnly CurrentMonth = new(Today.Year, Today.Month, 1);

    private static (GoalService, TransactionCategoryService) CreateServices(TestHelper helper)
    {
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(np => np.Today).Returns(Today);

        var categoryService = new TransactionCategoryService(
            Mock.Of<ILogger<ITransactionCategoryService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var budgetService = new BudgetService(
            Mock.Of<ILogger<IBudgetService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );

        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            helper.UserDataContext,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            categoryService,
            budgetService
        );

        return (goalService, categoryService);
    }

    private static GoalCreateRequest CreateRequest(string name, decimal amount = 1000) =>
        new()
        {
            Name = name,
            Amount = amount,
            MonthlyContribution = 100,
            AccountIds = [],
            CategoryName = name,
        };

    private static Category AddCategory(
        TestHelper helper,
        string value,
        string parent,
        string categoryType = TransactionCategoryTypes.Expense
    )
    {
        var category = new Category
        {
            Value = value,
            Parent = parent,
            CategoryType = categoryType,
            UserID = helper.demoUser.Id,
        };
        helper.UserDataContext.TransactionCategories.Add(category);
        helper.UserDataContext.SaveChanges();
        return category;
    }

    private static Account AddAccount(TestHelper helper)
    {
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.Accounts.Add(account);
        return account;
    }

    private static Transaction AddTransaction(
        TestHelper helper,
        Account account,
        decimal amount,
        DateOnly date,
        string? category,
        string? subcategory
    )
    {
        var transaction = new TransactionFaker([account.ID]).Generate();
        transaction.Amount = amount;
        transaction.Date = date;
        transaction.Category = category;
        transaction.Subcategory = subcategory;
        transaction.Deleted = null;
        helper.UserDataContext.Transactions.Add(transaction);
        return transaction;
    }

    private static Budget AddBudget(
        TestHelper helper,
        string category,
        decimal limit,
        DateOnly? month = null
    )
    {
        var budget = new Budget
        {
            Month = month ?? new DateOnly(Today.Year, Today.Month, 1),
            Category = category,
            Limit = limit,
            UserID = helper.demoUser.Id,
        };
        helper.UserDataContext.Budgets.Add(budget);
        return budget;
    }

    private static AutomaticRule AddRuleSettingCategory(TestHelper helper, string category)
    {
        var rule = new AutomaticRule { UserID = helper.demoUser.Id };
        rule.Actions.Add(
            new RuleAction
            {
                Field = AutomaticRuleConstants.TransactionFields.Category,
                Operator = "set",
                Value = category,
                RuleID = rule.ID,
            }
        );
        helper.UserDataContext.AutomaticRules.Add(rule);
        return rule;
    }
}
