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
    public async Task CreateGoalAsync_WhenBuiltInCategoriesDisabled_ShouldStillUseTheGoalsCategory()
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
        categories.Should().NotContain(c => c.Value == "Goals");
        categories.Should().ContainSingle(c => c.Value == "Trip" && c.Parent == "Goals");
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenBuiltInCategoriesAreTurnedBackOn_ShouldShowGoalsOnce()
    {
        // Arrange
        var helper = new TestHelper();
        var userSettings = new UserSettingsFaker(helper.demoUser.Id).Generate();
        userSettings.DisableBuiltInTransactionCategories = true;
        helper.UserDataContext.UserSettings.Add(userSettings);
        helper.UserDataContext.SaveChanges();
        var (goalService, categoryService) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var transaction = AddTransaction(helper, AddAccount(helper), -50, Today, "Goals", "Trip");
        helper.UserDataContext.SaveChanges();
        var userSettingsService = CreateUserSettingsService(helper, categoryService);

        // Act
        await userSettingsService.UpdateUserSettingsAsync(
            helper.demoUser.Id,
            new UserSettingsUpdateRequest { DisableBuiltInTransactionCategories = false }
        );

        // Assert
        var categories = await categoryService.ReadTransactionCategoriesAsync(helper.demoUser.Id);
        categories.Should().ContainSingle(c => c.Value == "Goals");
        categories.Should().ContainSingle(c => c.Value == "Trip" && c.Parent == "Goals");
        transaction.Category.Should().Be("Goals");
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();
        goal.CurrentAmount.Should().Be(50);
    }

    [Fact]
    public async Task UpdateUserSettingsAsync_WhenBuiltInCategoriesAreToggled_ShouldKeepGoalsUnderOneParent()
    {
        // Arrange
        var helper = new TestHelper();
        var userSettings = new UserSettingsFaker(helper.demoUser.Id).Generate();
        userSettings.DisableBuiltInTransactionCategories = false;
        helper.UserDataContext.UserSettings.Add(userSettings);
        helper.UserDataContext.SaveChanges();
        var (goalService, categoryService) = CreateServices(helper);
        var userSettingsService = CreateUserSettingsService(helper, categoryService);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var transaction = AddTransaction(helper, AddAccount(helper), -50, Today, "Goals", "Trip");
        helper.UserDataContext.SaveChanges();

        // Act and assert
        await SetDisabledAsync(true);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Car"));
        await AssertGoalsAreGroupedAsync();
        await SetDisabledAsync(false);
        await AssertGoalsAreGroupedAsync();
        await SetDisabledAsync(true);
        await AssertGoalsAreGroupedAsync();
        await SetDisabledAsync(false);
        await AssertGoalsAreGroupedAsync();

        Task SetDisabledAsync(bool disabled) =>
            userSettingsService.UpdateUserSettingsAsync(
                helper.demoUser.Id,
                new UserSettingsUpdateRequest { DisableBuiltInTransactionCategories = disabled }
            );

        async Task AssertGoalsAreGroupedAsync()
        {
            var categories = await categoryService.ReadTransactionCategoriesAsync(
                helper.demoUser.Id
            );
            categories.Should().ContainSingle(c => c.Value == "Goals" && c.Parent == "");
            categories.Should().ContainSingle(c => c.Value == "Trip" && c.Parent == "Goals");
            categories.Should().ContainSingle(c => c.Value == "Car" && c.Parent == "Goals");
            transaction.Category.Should().Be("Goals");
            transaction.Subcategory.Should().Be("Trip");

            // Both goals budget 100, and the parent covers them, so they are counted once.
            helper
                .UserDataContext.Budgets.ToDictionary(b => b.Category, b => b.Limit)
                .Should()
                .BeEquivalentTo(
                    new Dictionary<string, decimal>
                    {
                        ["Goals"] = 200,
                        ["Trip"] = 100,
                        ["Car"] = 100,
                    }
                );
        }
    }

    [Fact]
    public async Task CreateGoalAsync_WhenGoalsIsAnIncomeCategory_ShouldCreateTopLevelExpenseCategory()
    {
        // Arrange
        var helper = new TestHelper();
        var userSettings = new UserSettingsFaker(helper.demoUser.Id).Generate();
        userSettings.DisableBuiltInTransactionCategories = true;
        helper.UserDataContext.UserSettings.Add(userSettings);
        AddCategory(helper, "Goals", "", TransactionCategoryTypes.Income);
        var (goalService, _) = CreateServices(helper);

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));

        // Assert
        var category = helper.UserDataContext.TransactionCategories.Single(c => c.Value == "Trip");
        category.Parent.Should().BeEmpty();
        category.CategoryType.Should().Be(TransactionCategoryTypes.Expense);
    }

    [Fact]
    public async Task CreateGoalAsync_WithCategoryAndNegativeAccountBalance_ShouldIgnoreTheBalance()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var creditCard = AddAccount(helper);
        creditCard.Balances.Add(
            new Balance
            {
                Amount = -500,
                Date = Today,
                AccountID = creditCard.ID,
            }
        );
        helper.UserDataContext.SaveChanges();
        var request = CreateRequest("Trip");
        request.AccountIds = [creditCard.ID];
        request.ApplyExistingBalanceTowardsGoal = false;

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        // Assert
        var goal = helper.UserDataContext.Goals.Single();
        goal.CategoryID.Should().NotBeNull();
        goal.InitialAmount.Should().Be(0);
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
        Func<Task> act = async () => await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalCategoryNotSupportedError");
        helper.UserDataContext.TransactionCategories.Should().BeEmpty();
        helper.UserDataContext.Goals.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateGoalAsync_WhenCategoryCannotBeCreated_ShouldNotLeaveAGoalBehind()
    {
        // Arrange
        var helper = new TestHelper();
        var userSettings = new UserSettingsFaker(helper.demoUser.Id).Generate();
        userSettings.DisableBuiltInTransactionCategories = true;
        helper.UserDataContext.UserSettings.Add(userSettings);
        helper.UserDataContext.SaveChanges();
        var (goalService, _) = CreateServices(helper, wrapCategoryService: _ =>
        {
            var failing = new Mock<ITransactionCategoryService>();
            failing
                .Setup(s =>
                    s.CreateTransactionCategoryAsync(
                        It.IsAny<Guid>(),
                        It.IsAny<ITransactionCategoryCreateRequest>()
                    )
                )
                .ThrowsAsync(new BudgetBoardServiceException("failed"));
            return failing.Object;
        });

        // Act
        Func<Task> act = async () =>
            await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));

        // Assert
        await act.Should().ThrowAsync<BudgetBoardServiceException>().WithMessage("failed");
        // A later save in the same request must not bring the goal back either.
        helper.UserDataContext.SaveChanges();
        helper.UserDataContext.Goals.Should().BeEmpty();
        helper.UserDataContext.Budgets.Should().BeEmpty();
    }
    #endregion

    #region Review follow-ups
    [Theory]
    [InlineData(250, 250)]
    [InlineData(-300, -300)]
    public async Task ReadGoalsAsync_WhenTransactionInGoalAccountIsUnlinked_ShouldFollowTheMoney(
        int amount,
        int expectedProgress
    )
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var savings = AddAccount(helper);
        helper.UserDataContext.SaveChanges();
        var request = CreateRequest("Trip");
        request.AccountIds = [savings.ID];
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);
        AddTransaction(helper, savings, amount, Today, "Goals", "Trip");
        helper.UserDataContext.SaveChanges();

        // Act
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();

        // Assert
        goal.CurrentAmount.Should().Be(expectedProgress);
    }

    [Theory]
    [InlineData("Vacation", "Vacation", "Vacation 2027")]
    [InlineData("Travel", "Travel", "Vacation 2027")]
    [InlineData("Vacation", "Fun Money", "Fun Money")]
    public async Task UpdateGoalAsync_WhenRenamed_ShouldOnlyRenameAnAutomaticCategoryName(
        string goalName,
        string categoryName,
        string expectedCategory
    )
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var request = CreateRequest(goalName);
        // "Travel" is a built-in category, so that goal gets "Travel Goal".
        request.CategoryName = categoryName;
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest
            {
                ID = helper.UserDataContext.Goals.Single().ID,
                Name = "Vacation 2027",
            }
        );

        // Assert
        helper.UserDataContext.TransactionCategories.Single().Value.Should().Be(expectedCategory);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public async Task CreateAndUpdateGoalAsync_WithCategoryAndNoPositiveTarget_ShouldThrow(
        int amount
    )
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);

        // Act
        Func<Task> create = async () =>
            await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Car", amount));
        await create.Should().ThrowAsync<BudgetBoardServiceException>();
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        Func<Task> update = async () =>
            await goalService.UpdateGoalAsync(
                helper.demoUser.Id,
                new GoalUpdateRequest
                {
                    ID = helper.UserDataContext.Goals.Single().ID,
                    Amount = amount,
                }
            );

        // Assert
        await update.Should().ThrowAsync<BudgetBoardServiceException>();
        helper.UserDataContext.Goals.Single().Amount.Should().Be(1000);
    }

    [Theory]
    // Checking to savings: the savings side is left out, so the budget shows the money moved.
    [InlineData(-100)]
    // And back again: the budget line goes down with the goal.
    [InlineData(100)]
    public async Task ReadTransactionsAsync_WhenTransferFundsAGoal_ShouldExcludeTheGoalAccountSide(
        int checkingAmount
    )
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var checking = AddAccount(helper);
        var savings = AddAccount(helper);
        helper.UserDataContext.SaveChanges();
        var request = CreateRequest("Trip");
        request.AccountIds = [savings.ID];
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);
        var checkingSide = AddTransaction(helper, checking, checkingAmount, Today, "Goals", "Trip");
        var savingsSide = AddTransaction(helper, savings, -checkingAmount, Today, null, null);
        var transactionService = CreateTransactionService(helper);
        helper.UserDataContext.SaveChanges();
        await transactionService.LinkTransactionsAsync(
            helper.demoUser.Id,
            new TransactionLinkRequest
            {
                TransactionID = checkingSide.ID,
                LinkedTransactionID = savingsSide.ID,
            }
        );

        // Act
        var transactions = await transactionService.ReadTransactionsAsync(
            helper.demoUser.Id,
            null,
            null,
            false,
            false,
            false
        );

        // Assert
        transactions.Should().HaveCount(2);
        transactions.Single(t => t.ExcludedFromTotals).ID.Should().Be(savingsSide.ID);
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();
        goal.CurrentAmount.Should().Be(-checkingAmount);
    }

    [Fact]
    public async Task ReadTransactionsAsync_WhenTransferMovesBetweenGoals_ShouldExcludeNeitherSide()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var europe = AddAccount(helper);
        var car = AddAccount(helper);
        helper.UserDataContext.SaveChanges();
        foreach (var (name, account) in new[] { ("Europe", europe), ("New car", car) })
        {
            var request = CreateRequest(name);
            request.AccountIds = [account.ID];
            await goalService.CreateGoalAsync(helper.demoUser.Id, request);
        }
        var source = AddTransaction(helper, europe, -100, Today, "Goals", "Europe");
        var target = AddTransaction(helper, car, 100, Today, null, null);
        var transactionService = CreateTransactionService(helper);
        helper.UserDataContext.SaveChanges();
        await transactionService.LinkTransactionsAsync(
            helper.demoUser.Id,
            new TransactionLinkRequest
            {
                TransactionID = source.ID,
                LinkedTransactionID = target.ID,
            }
        );
        target.Subcategory = "New car";
        helper.UserDataContext.SaveChanges();

        // Act
        var transactions = await transactionService.ReadTransactionsAsync(
            helper.demoUser.Id,
            null,
            null,
            false,
            false,
            false
        );

        // Assert
        transactions.Should().NotContain(t => t.ExcludedFromTotals);
        var goals = await goalService.ReadGoalsAsync(helper.demoUser.Id);
        goals.Single(g => g.Name == "Europe").CurrentAmount.Should().Be(-100);
        goals.Single(g => g.Name == "New car").CurrentAmount.Should().Be(100);
    }

    [Fact]
    public async Task CreateGoalAsync_OnRelationalDatabase_WhenSavingFails_ShouldNotLeaveACategory()
    {
        // Arrange
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<UserDataContext>().UseSqlite(connection).Options;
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
        var goalService = new GoalService(
            Mock.Of<ILogger<IGoalService>>(),
            context,
            Mock.Of<INowProvider>(np => np.Today == Today),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<INotificationDispatcher>(),
            categoryService,
            Mock.Of<IBudgetService>()
        );
        // The goal insert fails after its category is saved.
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER fail_goal BEFORE INSERT ON \"Goal\" BEGIN SELECT RAISE(ABORT, 'no'); END;"
        );

        // Act
        Func<Task> act = async () =>
            await goalService.CreateGoalAsync(user.Id, CreateRequest("Trip"));

        // Assert
        await act.Should().ThrowAsync<DbUpdateException>();
        (await context.TransactionCategories.AsNoTracking().CountAsync()).Should().Be(0);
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
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();

        // Assert
        goal.Category.Should().Be("Trip");
        goal.CurrentAmount.Should().Be(120);
        goal.PercentComplete.Should().Be(12);
        goal.MonthlyContributionProgress.Should().Be(20);
    }

    [Theory]
    // Money moved into the goal's account counts once, whichever side is linked first.
    [InlineData(-100, true, 100)]
    [InlineData(-100, false, 100)]
    // Money moved back out of the goal's account is taken off.
    [InlineData(40, true, -40)]
    [InlineData(40, false, -40)]
    public async Task ReadGoalsAsync_WhenTransferIsLinked_ShouldOnlyCountTheSideOutsideTheGoalAccounts(
        int checkingAmount,
        bool linkFromChecking,
        int expectedProgress
    )
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var checking = AddAccount(helper);
        var savings = AddAccount(helper);
        helper.UserDataContext.SaveChanges();

        var request = CreateRequest("Trip", 1000);
        request.AccountIds = [savings.ID];
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        var checkingSide = AddTransaction(helper, checking, checkingAmount, Today, "Goals", "Trip");
        var savingsSide = AddTransaction(helper, savings, -checkingAmount, Today, null, null);
        helper.UserDataContext.SaveChanges();

        // Linking gives both transactions the same category.
        await CreateTransactionService(helper)
            .LinkTransactionsAsync(
                helper.demoUser.Id,
                new TransactionLinkRequest
                {
                    TransactionID = linkFromChecking ? checkingSide.ID : savingsSide.ID,
                    LinkedTransactionID = linkFromChecking ? savingsSide.ID : checkingSide.ID,
                }
            );
        savingsSide.Subcategory.Should().Be("Trip");

        // Act
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();

        // Assert
        goal.CurrentAmount.Should().Be(expectedProgress);
        goal.MonthlyContributionProgress.Should().Be(expectedProgress);
    }

    [Theory]
    // Money moved into the goal's account, with the category on either side or on both.
    [InlineData(-100, false, true, 100)]
    [InlineData(-100, true, false, 100)]
    [InlineData(-100, true, true, 100)]
    // Money moved back out of the goal's account is taken off.
    [InlineData(40, false, true, -40)]
    public async Task ReadGoalsAsync_WhenLinkedTransferIsCategorizedLater_ShouldCountItOnce(
        int checkingAmount,
        bool categorizeChecking,
        bool categorizeSavings,
        int expectedProgress
    )
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var checking = AddAccount(helper);
        var savings = AddAccount(helper);
        helper.UserDataContext.SaveChanges();

        var request = CreateRequest("Trip", 1000);
        request.AccountIds = [savings.ID];
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        var checkingSide = AddTransaction(helper, checking, checkingAmount, Today, null, null);
        var savingsSide = AddTransaction(helper, savings, -checkingAmount, Today, null, null);
        helper.UserDataContext.SaveChanges();

        // Linking uncategorized transactions makes both of them a "Transfer".
        var transactionService = CreateTransactionService(helper);
        await transactionService.LinkTransactionsAsync(
            helper.demoUser.Id,
            new TransactionLinkRequest
            {
                TransactionID = checkingSide.ID,
                LinkedTransactionID = savingsSide.ID,
            }
        );
        var categorized = new List<Guid>();
        if (categorizeChecking)
            categorized.Add(checkingSide.ID);
        if (categorizeSavings)
            categorized.Add(savingsSide.ID);

        // Act
        await transactionService.UpdateTransactionsAsync(
            helper.demoUser.Id,
            categorized.Select(id => new TransactionUpdateRequest
            {
                ID = id,
                Category = new OptionalField<string?>("Goals"),
                Subcategory = new OptionalField<string?>("Trip"),
            })
        );
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();

        // Assert
        goal.CurrentAmount.Should().Be(expectedProgress);
        goal.MonthlyContributionProgress.Should().Be(expectedProgress);
    }

    [Fact]
    public async Task ReadGoalsAsync_WhenTransferStaysWithinTheGoalAccounts_ShouldNotCountIt()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var savings = AddAccount(helper);
        var otherSavings = AddAccount(helper);
        helper.UserDataContext.SaveChanges();

        var request = CreateRequest("Trip", 1000);
        request.AccountIds = [savings.ID, otherSavings.ID];
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        var source = AddTransaction(helper, savings, -100, Today, null, null);
        var target = AddTransaction(helper, otherSavings, 100, Today, null, null);
        helper.UserDataContext.SaveChanges();
        await CreateTransactionService(helper)
            .LinkTransactionsAsync(
                helper.demoUser.Id,
                new TransactionLinkRequest
                {
                    TransactionID = source.ID,
                    LinkedTransactionID = target.ID,
                }
            );
        target.Category = "Goals";
        target.Subcategory = "Trip";
        helper.UserDataContext.SaveChanges();

        // Act
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();

        // Assert
        goal.CurrentAmount.Should().Be(0);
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
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();

        // Assert
        helper.UserDataContext.TransactionCategories.Should().BeEmpty();
        goal.CategoryID.Should().BeNull();
        goal.CurrentAmount.Should().Be(400);
        goal.PercentComplete.Should().Be(40);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadGoalsAsync_WithCategory_ShouldIgnoreInterestOfTheAccounts(bool hasDate)
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var account = AddAccount(helper);
        account.InterestRate = 0.2M;
        account.Balances.Clear();
        account.Balances.Add(
            new Balance
            {
                Amount = -2000,
                Date = Today,
                AccountID = account.ID,
            }
        );
        helper.UserDataContext.SaveChanges();
        var request = CreateRequest("Trip", 10000);
        request.AccountIds = [account.ID];
        if (hasDate)
        {
            request.MonthlyContribution = null;
            request.CompleteDate = Today.AddMonths(50);
        }
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        // Act
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();

        // Assert
        goal.InterestRate.Should().Be(0);
        goal.MonthlyContribution.Should().Be(hasDate ? 200 : 100);
        goal.CompleteDate.Should().Be(hasDate ? Today.AddMonths(50) : CurrentMonth.AddMonths(100));
    }

    [Fact]
    public async Task ReadGoalsAsync_WithCategory_ShouldForecastFromTheCategory()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var account = AddAccount(helper);
        account.InterestRate = 0.2M;
        account.Balances.Clear();
        account.Balances.Add(
            new Balance
            {
                Amount = 5000,
                Date = Today,
                AccountID = account.ID,
            }
        );
        // Spending from an account outside the goal's own counts towards it.
        var checking = AddAccount(helper);
        var request = CreateRequest("Trip");
        request.AccountIds = [account.ID];
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);
        var goalId = helper.UserDataContext.Goals.Single().ID;
        AddTransaction(helper, checking, -240, Today.AddMonths(-2), "Goals", "Trip");
        AddTransaction(helper, checking, -60, Today, "Goals", "Trip");
        helper.UserDataContext.SaveChanges();

        // Act
        var forecast = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single().Forecast!;
        var tried = await goalService.ReadForecastAsync(helper.demoUser.Id, goalId, 350);

        // Assert
        forecast.Status.Should().Be(GoalForecastStatus.Reached);
        forecast.MonthlyContribution.Should().Be(100);
        // 240 over the two complete months since the first one.
        forecast.UsualMonthlyContribution.Should().Be(120);
        forecast.Balances[0].Balance.Should().Be(300);
        forecast.Months.Should().Be(7);
        forecast.CompletionDate.Should().Be(CurrentMonth.AddMonths(7));
        forecast.TotalInterest.Should().Be(0);
        tried!.Months.Should().Be(2);
    }

    [Fact]
    public async Task ReadGoalsAsync_WithCategoryAndDate_ShouldForecastReachingTheGoalInTime()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await CreateGoalWithDateAsync(helper, goalService, Today.AddMonths(3));

        // Act
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();

        // Assert
        // A third of 1000, rounded up so that no cent is missing after three months.
        goal.MonthlyContribution.Should().Be(333.34M);
        goal.Forecast!.MonthlyContribution.Should().Be(333.34M);
        goal.Forecast.Months.Should().Be(3);
        GetTripLimit(helper).Should().Be(333.34M);
    }

    [Fact]
    public async Task CreateGoalAsync_WithCategoryAndPayoffStrategy_ShouldThrow()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var account = AddAccount(helper);
        account.Balances.Clear();
        account.Balances.Add(
            new Balance
            {
                Amount = -2000,
                Date = Today,
                AccountID = account.ID,
            }
        );
        helper.UserDataContext.SaveChanges();
        var request = CreateRequest("Trip");
        request.AccountIds = [account.ID];
        request.PayoffStrategy = GoalPayoffStrategy.Snowball;

        // Act
        Func<Task> act = async () => await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalInvalidPayoffStrategyError");
        helper.UserDataContext.TransactionCategories.Should().BeEmpty();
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
            new GoalUpdateRequest { ID = goal.ID, Name = "Europe " }
        );

        // Assert
        goal.Name.Should().Be("Europe ");
        helper.UserDataContext.TransactionCategories.Single().Value.Should().Be("Europe");
        transaction.Subcategory.Should().Be("Europe");
        budget.Category.Should().Be("Europe");
        rule.Actions.Single().Value.Should().Be("Europe");
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenRenamed_ShouldKeepRecurringRulesMatching()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goal = helper.UserDataContext.Goals.Single();
        var account = AddAccount(helper);
        var rule = AddRecurringRule(helper, account, "Goals", "Trip");
        var otherRule = AddRecurringRule(helper, account, "Travel", "Hotel");
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goal.ID, Name = "Holiday" }
        );

        // Assert
        (rule.Category, rule.Subcategory).Should().Be(("Goals", "Holiday"));
        (otherRule.Category, otherRule.Subcategory).Should().Be(("Travel", "Hotel"));
        var transaction = AddTransaction(helper, account, -50, Today, "Goals", "Holiday");
        transaction.MerchantName = "Travel Agency";
        helper.UserDataContext.SaveChanges();
        await CreateRecurringRuleService(helper)
            .MatchTransactionAsync(helper.demoUser.Id, transaction);
        transaction.RecurringRuleID.Should().Be(rule.ID);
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

    [Fact]
    public async Task UpdateGoalAsync_WhenAccountIsAdded_ShouldCountLinkedTransfersIntoIt()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var checking = AddAccount(helper);
        var savings = AddAccount(helper);
        helper.UserDataContext.SaveChanges();
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goalId = helper.UserDataContext.Goals.Single().ID;

        var checkingSide = AddTransaction(helper, checking, -100, Today, "Goals", "Trip");
        var savingsSide = AddTransaction(helper, savings, 100, Today, null, null);
        helper.UserDataContext.SaveChanges();
        await CreateTransactionService(helper)
            .LinkTransactionsAsync(
                helper.demoUser.Id,
                new TransactionLinkRequest
                {
                    TransactionID = checkingSide.ID,
                    LinkedTransactionID = savingsSide.ID,
                }
            );
        (await goalService.ReadGoalsAsync(helper.demoUser.Id))
            .Single()
            .CurrentAmount.Should()
            .Be(0);

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goalId, AccountIds = [savings.ID] }
        );
        // Leaving the accounts out of an update keeps them.
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goalId, Amount = 2000 }
        );

        // Assert
        var goal = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();
        goal.Accounts.Single().ID.Should().Be(savings.ID);
        goal.CurrentAmount.Should().Be(100);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenAccountsChange_ShouldKeepDeletedAccounts()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var removed = AddAccount(helper);
        var deleted = AddAccount(helper);
        var added = AddAccount(helper);
        helper.UserDataContext.SaveChanges();
        var request = CreateRequest("Trip");
        request.AccountIds = [removed.ID, deleted.ID];
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);
        deleted.Deleted = DateTime.UtcNow;
        helper.UserDataContext.SaveChanges();
        var goal = helper.UserDataContext.Goals.Single();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goal.ID, AccountIds = [added.ID] }
        );

        // Assert
        goal.Accounts.Select(a => a.ID).Should().BeEquivalentTo([added.ID, deleted.ID]);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenAccountDoesNotExist_ShouldThrowAndKeepAccounts()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var savings = AddAccount(helper);
        helper.UserDataContext.SaveChanges();
        var request = CreateRequest("Trip");
        request.AccountIds = [savings.ID];
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);
        var goal = helper.UserDataContext.Goals.Single();

        // Act
        Func<Task> act = async () =>
            await goalService.UpdateGoalAsync(
                helper.demoUser.Id,
                new GoalUpdateRequest { ID = goal.ID, AccountIds = [Guid.NewGuid()] }
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalCreateInvalidAccountError");
        goal.Accounts.Single().ID.Should().Be(savings.ID);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenGoalHasNoCategory_ShouldNotChangeAccounts()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var savings = AddAccount(helper);
        var other = AddAccount(helper);
        helper.UserDataContext.SaveChanges();
        var request = CreateRequest("Trip");
        request.CategoryName = null;
        request.AccountIds = [savings.ID];
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);
        var goal = helper.UserDataContext.Goals.Single();

        // Act
        Func<Task> act = async () =>
            await goalService.UpdateGoalAsync(
                helper.demoUser.Id,
                new GoalUpdateRequest { ID = goal.ID, AccountIds = [other.ID] }
            );

        // Assert
        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("GoalUpdateAccountsError");
        goal.Accounts.Single().ID.Should().Be(savings.ID);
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
    public async Task DeleteGoalAsync_WithCategory_ShouldMoveRecurringRulesToParent()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        AddCategory(helper, "Flights", "Trip");
        var goal = helper.UserDataContext.Goals.Single();
        var account = AddAccount(helper);
        var rule = AddRecurringRule(helper, account, "Goals", "Trip");
        var childRule = AddRecurringRule(helper, account, "Trip", "Flights");
        var otherRule = AddRecurringRule(helper, account, "Travel", null);
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.DeleteGoalAsync(helper.demoUser.Id, goal.ID);

        // Assert
        (rule.Category, rule.Subcategory).Should().Be(("Goals", null));
        (childRule.Category, childRule.Subcategory).Should().Be(("Goals", "Flights"));
        (otherRule.Category, otherRule.Subcategory).Should().Be(("Travel", null));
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
        // A "Goals" category of the user's own, which can be deleted unlike the built-in one.
        AddCategory(helper, "Goals", "");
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
        var options = new DbContextOptionsBuilder<UserDataContext>().UseSqlite(connection).Options;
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

    [Fact]
    public async Task DeleteGoalAsync_WhenCategoryIsTopLevel_ShouldKeepHistoryInGoals()
    {
        // Arrange
        var helper = new TestHelper();
        var userSettings = new UserSettingsFaker(helper.demoUser.Id).Generate();
        userSettings.DisableBuiltInTransactionCategories = false;
        helper.UserDataContext.UserSettings.Add(userSettings);
        helper.UserDataContext.SaveChanges();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goal = helper.UserDataContext.Goals.Single();
        var child = AddCategory(helper, "Flights", "Trip");
        goal.Category!.Parent = string.Empty;
        userSettings.DisableBuiltInTransactionCategories = true;
        var account = AddAccount(helper);
        var transaction = AddTransaction(helper, account, -50, Today, "Trip", null);
        var childTransaction = AddTransaction(helper, account, -50, Today, "Trip", "Flights");
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.DeleteGoalAsync(helper.demoUser.Id, goal.ID);

        // Assert
        helper.UserDataContext.TransactionCategories.Should().NotContain(c => c.Value == "Goals");
        child.Parent.Should().Be("Goals");
        transaction.Category.Should().Be("Goals");
        transaction.Subcategory.Should().BeNull();
        childTransaction.Category.Should().Be("Goals");
        childTransaction.Subcategory.Should().Be("Flights");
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
        var movedTransaction = AddTransaction(helper, account, -50, Today, "Travel", "Trip");
        var otherTransaction = AddTransaction(helper, account, -20, Today, "Travel", "Hotel");
        helper.UserDataContext.SaveChanges();

        // Act
        await categoryService.ClearBuiltInTransactionCategoryReferencesAsync(helper.demoUser.Id);

        // Assert
        goalTransaction.Category.Should().Be("Goals");
        goalTransaction.Subcategory.Should().Be("Trip");
        movedTransaction.Category.Should().Be("Trip");
        movedTransaction.Subcategory.Should().BeNull();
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
    public async Task UpdateGoalAsync_WhenContributionDoesNotChange_ShouldKeepEditedBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        await goalService.CreateGoalAsync(helper.demoUser.Id, CreateRequest("Trip"));
        var goal = helper.UserDataContext.Goals.Single();
        var budget = helper.UserDataContext.Budgets.Single(b => b.Category == "Trip");
        budget.Limit = 60;
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest
            {
                ID = goal.ID,
                Amount = 2000,
                MonthlyContribution = new OptionalField<decimal?>(100),
            }
        );

        // Assert
        goal.Amount.Should().Be(2000);
        budget.Limit.Should().Be(60);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenCompleteDateChanges_ShouldBudgetNewEstimate()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var request = CreateRequest("Trip", 1200);
        request.MonthlyContribution = null;
        request.CompleteDate = Today.AddMonths(12);
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);
        var goal = helper.UserDataContext.Goals.Single();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest
            {
                ID = goal.ID,
                CompleteDate = new OptionalField<DateOnly?>(Today.AddMonths(6)),
            }
        );

        // Assert
        helper.UserDataContext.Budgets.Single(b => b.Category == "Trip").Limit.Should().Be(200);
    }

    [Theory]
    // Due this month, and everything so far was put in this month.
    [InlineData(0, 900, 0, 1100)]
    [InlineData(200, 300, 3, 300)]
    // Money was moved back out this month.
    [InlineData(500, -200, 5, 120)]
    // The goal is reached with what was put in this month.
    [InlineData(900, 250, 2, 100)]
    // The goal is past its date.
    [InlineData(400, 100, -1, 700)]
    public async Task UpdateGoalAsync_WhenGoalHasDate_ShouldBudgetFromTheProgressBeforeThisMonth(
        int savedBefore,
        int savedThisMonth,
        int monthsLeft,
        int expected
    )
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var goal = await CreateGoalWithDateAsync(helper, goalService, Today.AddMonths(monthsLeft));
        var account = AddAccount(helper);
        AddTransaction(helper, account, -savedBefore, Today.AddMonths(-1), "Goals", "Trip");
        AddTransaction(helper, account, -savedThisMonth, Today, "Goals", "Trip");
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goal.ID, Amount = 1100 }
        );

        // Assert
        GetTripLimit(helper).Should().Be(expected);
        var response = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();
        response.MonthlyContribution.Should().Be(expected);
        response.MonthlyContributionProgress.Should().Be(savedThisMonth);
        response.CurrentAmount.Should().Be(savedBefore + savedThisMonth);
    }

    [Theory]
    [InlineData("2026-01-01", "2025-12-31")]
    [InlineData("2026-12-31", "2026-11-30")]
    [InlineData("2028-02-29", "2028-01-31")]
    public async Task UpdateGoalAsync_AtTheEdgeOfAMonth_ShouldOnlyLeaveOutThisMonth(
        string todayText,
        string endOfLastMonthText
    )
    {
        // Arrange
        var today = DateOnly.Parse(todayText);
        var endOfLastMonth = DateOnly.Parse(endOfLastMonthText);
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper, today);
        var goal = await CreateGoalWithDateAsync(
            helper,
            goalService,
            new DateOnly(today.Year, today.Month, 1).AddMonths(2)
        );
        var account = AddAccount(helper);
        AddTransaction(helper, account, -100, endOfLastMonth, "Goals", "Trip");
        AddTransaction(helper, account, -50, endOfLastMonth.AddDays(1), "Goals", "Trip");
        AddTransaction(helper, account, -25, today, "Goals", "Trip");
        // Not counted before its day.
        AddTransaction(helper, account, -10, today.AddDays(1), "Goals", "Trip");
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goal.ID, Amount = 1100 }
        );

        // Assert
        var budget = helper.UserDataContext.Budgets.Single(b => b.Category == "Trip");
        budget.Month.Should().Be(new DateOnly(today.Year, today.Month, 1));
        budget.Limit.Should().Be(500);
        var response = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();
        response.MonthlyContribution.Should().Be(500);
        response.MonthlyContributionProgress.Should().Be(75);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenGoalWasReachedBeforeThisMonth_ShouldNeedNothingAndKeepBudget()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var goal = await CreateGoalWithDateAsync(helper, goalService, Today.AddMonths(2));
        AddTransaction(helper, AddAccount(helper), -600, Today.AddMonths(-1), "Goals", "Trip");
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goal.ID, Amount = 500 }
        );

        // Assert
        var response = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();
        response.MonthlyContribution.Should().Be(0);
        GetTripLimit(helper).Should().Be(500);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenDateOrContributionChanges_ShouldBudgetWhatThisMonthNeeds()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var goal = await CreateGoalWithDateAsync(helper, goalService, Today.AddMonths(2));
        var account = AddAccount(helper);
        AddTransaction(helper, account, -200, Today.AddMonths(-1), "Goals", "Trip");
        AddTransaction(helper, account, -300, Today, "Goals", "Trip");
        helper.UserDataContext.SaveChanges();

        // Act & Assert
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest
            {
                ID = goal.ID,
                CompleteDate = new OptionalField<DateOnly?>(Today.AddMonths(4)),
            }
        );
        GetTripLimit(helper).Should().Be(200);

        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest
            {
                ID = goal.ID,
                CompleteDate = new OptionalField<DateOnly?>(null),
                MonthlyContribution = new OptionalField<decimal?>(75),
            }
        );
        GetTripLimit(helper).Should().Be(75);

        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest
            {
                ID = goal.ID,
                CompleteDate = new OptionalField<DateOnly?>(Today.AddMonths(8)),
                MonthlyContribution = new OptionalField<decimal?>(null),
            }
        );
        GetTripLimit(helper).Should().Be(100);
    }

    [Theory]
    // The linked transfer of last month only counts with the account, so less is needed now.
    [InlineData(true, 200)]
    // The contribution is fixed, so the budget the user set stays.
    [InlineData(false, 40)]
    public async Task UpdateGoalAsync_WhenAccountsChange_ShouldOnlyBudgetAgainWhenTheEstimateChanges(
        bool hasDate,
        int expected
    )
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var goal = await CreateGoalWithDateAsync(helper, goalService, Today.AddMonths(4));
        if (!hasDate)
        {
            goal.CompleteDate = null;
            goal.MonthlyContribution = 100;
        }
        var savings = AddAccount(helper);
        var lastMonth = Today.AddMonths(-1);
        var sent = AddTransaction(helper, AddAccount(helper), -200, lastMonth, "Goals", "Trip");
        var received = AddTransaction(helper, savings, 200, lastMonth, "Goals", "Trip");
        helper.UserDataContext.Add(
            new TransactionLink { SourceTransactionID = sent.ID, TargetTransactionID = received.ID }
        );
        helper.UserDataContext.Budgets.Single(b => b.Category == "Trip").Limit = 40;
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest { ID = goal.ID, AccountIds = [savings.ID] }
        );

        // Assert
        GetTripLimit(helper).Should().Be(expected);
    }

    [Fact]
    public async Task UpdateGoalAsync_WhenEstimateDoesNotChange_ShouldKeepEditedBudgetOfGoalWithDate()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var goal = await CreateGoalWithDateAsync(helper, goalService, Today.AddMonths(4));
        var account = AddAccount(helper);
        AddTransaction(helper, account, -300, Today, "Goals", "Trip");
        helper.UserDataContext.Budgets.Single(b => b.Category == "Trip").Limit = 40;
        helper.UserDataContext.SaveChanges();

        // Act
        await goalService.UpdateGoalAsync(
            helper.demoUser.Id,
            new GoalUpdateRequest
            {
                ID = goal.ID,
                Name = "Holiday",
                Amount = goal.Amount,
                CompleteDate = new OptionalField<DateOnly?>(goal.CompleteDate),
                AccountIds = [account.ID],
            }
        );

        // Assert
        var budget = helper.UserDataContext.Budgets.Single(b => b.Category == "Holiday");
        budget.Limit.Should().Be(40);
    }

    [Fact]
    public async Task CreateGoalAsync_WhenDueThisMonth_ShouldBudgetTheFullAmount()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);

        // Act
        await CreateGoalWithDateAsync(helper, goalService, Today);

        // Assert
        GetTripLimit(helper).Should().Be(1000);
    }

    [Fact]
    public async Task ReadGoalsAsync_WithoutCategory_ShouldStillEstimateFromTheFullBalance()
    {
        // Arrange
        var helper = new TestHelper();
        var (goalService, _) = CreateServices(helper);
        var account = AddAccount(helper);
        account.Balances.Clear();
        account.Balances.Add(
            new Balance
            {
                Amount = 400,
                Date = Today,
                AccountID = account.ID,
            }
        );
        AddTransaction(helper, account, 300, Today, null, null);
        helper.UserDataContext.SaveChanges();
        var request = CreateRequest("Trip");
        request.CategoryName = null;
        request.AccountIds = [account.ID];
        request.ApplyExistingBalanceTowardsGoal = true;
        request.MonthlyContribution = null;
        request.CompleteDate = Today.AddMonths(3);

        // Act
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        // Assert
        var response = (await goalService.ReadGoalsAsync(helper.demoUser.Id)).Single();
        response.MonthlyContribution.Should().Be(200);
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

    private static decimal GetTripLimit(TestHelper helper) =>
        helper.UserDataContext.Budgets.Single(b => b.Category == "Trip").Limit;

    /// <summary>Creates a goal of 1000 for the category "Trip". The date may be in the past.</summary>
    private static async Task<Goal> CreateGoalWithDateAsync(
        TestHelper helper,
        GoalService goalService,
        DateOnly completeDate
    )
    {
        var request = CreateRequest("Trip");
        request.MonthlyContribution = null;
        request.CompleteDate = completeDate < Today ? Today : completeDate;
        await goalService.CreateGoalAsync(helper.demoUser.Id, request);

        var goal = helper.UserDataContext.Goals.Single();
        goal.CompleteDate = completeDate;
        helper.UserDataContext.SaveChanges();
        return goal;
    }

    private static RecurringRule AddRecurringRule(
        TestHelper helper,
        Account account,
        string? category,
        string? subcategory
    )
    {
        var rule = new RecurringRule
        {
            UserID = helper.demoUser.Id,
            AccountID = account.ID,
            MerchantName = "Travel Agency",
            Category = category,
            Subcategory = subcategory,
            StartDate = Today,
            Amount = -50,
        };
        helper.UserDataContext.RecurringRules.Add(rule);
        return rule;
    }

    private static (GoalService, TransactionCategoryService) CreateServices(
        TestHelper helper,
        DateOnly? today = null,
        Func<ITransactionCategoryService, ITransactionCategoryService>? wrapCategoryService = null
    )
    {
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(np => np.Today).Returns(today ?? Today);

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
            wrapCategoryService?.Invoke(categoryService) ?? categoryService,
            budgetService
        );

        return (goalService, categoryService);
    }

    private static UserSettingsService CreateUserSettingsService(
        TestHelper helper,
        ITransactionCategoryService categoryService
    ) =>
        new(
            Mock.Of<ILogger<IUserSettingsService>>(),
            helper.UserDataContext,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            categoryService,
            Mock.Of<IAccountTypeService>(),
            Mock.Of<IAssetTypeService>()
        );

    private static RecurringRuleService CreateRecurringRuleService(TestHelper helper)
    {
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(np => np.Today).Returns(Today);
        return new RecurringRuleService(
            Mock.Of<ILogger<IRecurringRuleService>>(),
            helper.UserDataContext,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
    }

    private static TransactionService CreateTransactionService(TestHelper helper) =>
        new(
            Mock.Of<ILogger<ITransactionService>>(),
            helper.UserDataContext,
            Mock.Of<INowProvider>(),
            Mock.Of<IAutomaticTransactionCategorizerService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ITagService>(),
            Mock.Of<IRecurringRuleService>(),
            TestHelper.CreateMockNotificationActivityService()
        );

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
