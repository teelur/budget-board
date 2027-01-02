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
public class AutomaticTransactionCategorizerServiceTests
{
    private static readonly DateTime FixedNow = new(2026, 8, 5, 12, 34, 56, DateTimeKind.Utc);
    private static readonly byte[] ModelBytes = CreateModel();

    #region TrainCategorizerAsync
    [Fact]
    public async Task TrainCategorizerAsync_WhenUserDoesNotExist_ThrowsInvalidUserError()
    {
        var helper = new TestHelper();
        var service = CreateService(helper);

        Func<Task> act = async () =>
            await service.TrainCategorizerAsync(Guid.NewGuid(), new TrainAutoCategorizerRequest());

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidUserError");
    }

    [Fact]
    public async Task TrainCategorizerAsync_WhenUserSettingsDoNotExist_ThrowsUserSettingsNotFoundError()
    {
        var helper = new TestHelper();
        var service = CreateService(helper);

        Func<Task> act = async () =>
            await service.TrainCategorizerAsync(
                helper.demoUser.Id,
                new TrainAutoCategorizerRequest()
            );

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("UserSettingsNotFoundError");
    }

    [Fact]
    public async Task TrainCategorizerAsync_WhenNoTransactionsAreEligible_ThrowsNoTransactionsError()
    {
        var helper = new TestHelper();
        AddUserSettings(helper);
        var deletedAccount = AddAccount(helper, deleted: true);
        var activeAccount = AddAccount(helper);

        AddTransactions(
            helper,
            deletedAccount,
            [CreateTransaction(deletedAccount, "Valid Merchant", "Valid Category")]
        );
        AddTransactions(
            helper,
            activeAccount,
            [
                CreateTransaction(
                    activeAccount,
                    "Deleted Transaction",
                    "Valid Category",
                    deleted: FixedNow
                ),
                CreateTransaction(activeAccount, "Null Category", null),
                CreateTransaction(activeAccount, "Empty Category", string.Empty),
                CreateTransaction(activeAccount, null, "Valid Category"),
                CreateTransaction(activeAccount, string.Empty, "Valid Category"),
            ]
        );

        var service = CreateService(helper);

        Func<Task> act = async () =>
            await service.TrainCategorizerAsync(
                helper.demoUser.Id,
                new TrainAutoCategorizerRequest()
            );

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutoCategorizerTrainingNoTransactions");
        helper.UserDataContext.AutoCategorizerModels.Should().BeEmpty();
    }

    [Fact]
    public async Task TrainCategorizerAsync_WhenStartDateExcludesTransactions_ThrowsNoTransactionsError()
    {
        var helper = new TestHelper();
        AddUserSettings(helper);
        var account = AddAccount(helper);
        AddTransactions(
            helper,
            account,
            [CreateTransaction(account, "Merchant", "Category", date: new DateOnly(2025, 1, 1))]
        );
        var service = CreateService(helper);

        Func<Task> act = async () =>
            await service.TrainCategorizerAsync(
                helper.demoUser.Id,
                new TrainAutoCategorizerRequest { StartDate = new DateOnly(2025, 1, 2) }
            );

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutoCategorizerTrainingNoTransactions");
    }

    [Fact]
    public async Task TrainCategorizerAsync_WhenEndDateExcludesTransactions_ThrowsNoTransactionsError()
    {
        var helper = new TestHelper();
        AddUserSettings(helper);
        var account = AddAccount(helper);
        AddTransactions(
            helper,
            account,
            [CreateTransaction(account, "Merchant", "Category", date: new DateOnly(2025, 1, 2))]
        );
        var service = CreateService(helper);

        Func<Task> act = async () =>
            await service.TrainCategorizerAsync(
                helper.demoUser.Id,
                new TrainAutoCategorizerRequest { EndDate = new DateOnly(2025, 1, 1) }
            );

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutoCategorizerTrainingNoTransactions");
    }

    [Fact]
    public async Task TrainCategorizerAsync_WhenDateRangeIsValid_StoresModelAndTrainingMetadata()
    {
        var helper = new TestHelper();
        var settings = AddUserSettings(helper);
        var account = AddAccount(helper);
        AddTransactions(helper, account, CreateTrainingTransactions(account));
        var service = CreateService(helper);

        await service.TrainCategorizerAsync(
            helper.demoUser.Id,
            new TrainAutoCategorizerRequest
            {
                StartDate = new DateOnly(2025, 1, 2),
                EndDate = new DateOnly(2025, 1, 6),
            }
        );

        var model = helper.UserDataContext.AutoCategorizerModels.Should().ContainSingle().Subject;
        model.UserID.Should().Be(helper.demoUser.Id);
        model.Data.Should().NotBeEmpty();
        settings.AutoCategorizerLastTrained.Should().Be(new DateOnly(2026, 8, 5));
        settings.AutoCategorizerModelStartDate.Should().Be(new DateOnly(2025, 1, 2));
        settings.AutoCategorizerModelEndDate.Should().Be(new DateOnly(2025, 1, 6));
    }

    [Fact]
    public async Task TrainCategorizerAsync_WhenModelAlreadyExists_ReplacesExistingModel()
    {
        var helper = new TestHelper();
        AddUserSettings(helper);
        AddModel(helper, [1, 2, 3]);
        var account = AddAccount(helper);
        AddTransactions(helper, account, CreateTrainingTransactions(account));
        var service = CreateService(helper);

        await service.TrainCategorizerAsync(helper.demoUser.Id, new TrainAutoCategorizerRequest());

        var model = helper.UserDataContext.AutoCategorizerModels.Should().ContainSingle().Subject;
        model.Data.Length.Should().BeGreaterThan(3);
    }
    #endregion

    #region AutoCategorizeTransactionAsync
    [Fact]
    public async Task AutoCategorizeTransactionAsync_WhenUserDoesNotExist_ThrowsInvalidUserError()
    {
        var helper = new TestHelper();
        var service = CreateService(helper);

        Func<Task> act = async () =>
            await service.AutoCategorizeTransactionAsync(
                Guid.NewGuid(),
                new Transaction
                {
                    Amount = 1,
                    Date = new DateOnly(2025, 1, 1),
                    Source = TransactionSource.Manual,
                    AccountID = Guid.NewGuid(),
                    MerchantName = "Merchant",
                }
            );

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("InvalidUserError");
    }

    [Fact]
    public async Task AutoCategorizeTransactionAsync_LoadsNoPastTransactions()
    {
        var helper = new TestHelper();
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        var past = new TransactionFaker([account.ID]).Generate(3);
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.AddRange(past);
        await helper.UserDataContext.SaveChangesAsync();
        helper.UserDataContext.ChangeTracker.Clear();

        await CreateService(helper)
            .AutoCategorizeTransactionAsync(
                helper.demoUser.Id,
                CreateTransaction(CreateAccountForPrediction(), "Merchant", "")
            );

        helper.UserDataContext.ChangeTracker.Entries<Transaction>().Should().BeEmpty();
    }

    [Fact]
    public async Task AutoCategorizeTransactionAsync_WhenSettingsAreMissing_LeavesTransactionUnchanged()
    {
        var helper = new TestHelper();
        AddModel(helper, ModelBytes);
        var service = CreateService(helper);
        var transaction = CreateTransaction(
            CreateAccountForPrediction(),
            "Merchant",
            "Original",
            subcategory: "Existing"
        );

        await service.AutoCategorizeTransactionAsync(helper.demoUser.Id, transaction);

        transaction.Category.Should().Be("Original");
        transaction.Subcategory.Should().Be("Existing");
    }

    [Fact]
    public async Task AutoCategorizeTransactionAsync_WhenAutoCategorizerIsDisabled_LeavesTransactionUnchanged()
    {
        var helper = new TestHelper();
        AddUserSettings(helper);
        AddModel(helper, ModelBytes);
        var service = CreateService(helper);
        var transaction = CreateTransaction(
            CreateAccountForPrediction(),
            "Merchant",
            "Original",
            subcategory: "Existing"
        );

        await service.AutoCategorizeTransactionAsync(helper.demoUser.Id, transaction);

        transaction.Category.Should().Be("Original");
        transaction.Subcategory.Should().Be("Existing");
    }

    [Fact]
    public async Task AutoCategorizeTransactionAsync_WhenModelIsMissing_LeavesTransactionUnchanged()
    {
        var helper = new TestHelper();
        AddUserSettings(helper, enabled: true);
        var service = CreateService(helper);
        var transaction = CreateTransaction(
            CreateAccountForPrediction(),
            "Merchant",
            "Original",
            subcategory: "Existing"
        );

        await service.AutoCategorizeTransactionAsync(helper.demoUser.Id, transaction);

        transaction.Category.Should().Be("Original");
        transaction.Subcategory.Should().Be("Existing");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AutoCategorizeTransactionAsync_WhenStoredModelIsUnavailable_LeavesTransactionUnchanged(
        bool storesEmptyModel
    )
    {
        var helper = new TestHelper();
        AddUserSettings(helper, enabled: true);
        if (storesEmptyModel)
        {
            AddModel(helper, []);
        }
        var service = CreateService(helper);
        var transaction = CreateTransaction(
            CreateAccountForPrediction(),
            "Merchant",
            "Original",
            subcategory: "Existing"
        );

        await service.AutoCategorizeTransactionAsync(helper.demoUser.Id, transaction);

        transaction.Category.Should().Be("Original");
        transaction.Subcategory.Should().Be("Existing");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task AutoCategorizeTransactionAsync_WhenMerchantNameIsMissing_LeavesTransactionUnchanged(
        string? merchantName
    )
    {
        var helper = new TestHelper();
        AddUserSettings(helper, enabled: true, minimumProbability: 0);
        AddModel(helper, ModelBytes);
        var service = CreateService(helper);
        var transaction = CreateTransaction(
            CreateAccountForPrediction(),
            merchantName,
            "Original",
            subcategory: "Existing"
        );

        await service.AutoCategorizeTransactionAsync(helper.demoUser.Id, transaction);

        transaction.Category.Should().Be("Original");
        transaction.Subcategory.Should().Be("Existing");
    }

    [Fact]
    public async Task AutoCategorizeTransactionAsync_WhenPredictionMeetsThreshold_AssignsFullCategory()
    {
        var helper = new TestHelper();
        AddUserSettings(helper, enabled: true, minimumProbability: 0);
        AddModel(helper, ModelBytes);
        var service = CreateService(helper);
        var transaction = CreateTransaction(
            CreateAccountForPrediction(),
            "abc def ghi",
            "Original",
            amount: 1.0M,
            subcategory: "Existing"
        );

        await service.AutoCategorizeTransactionAsync(helper.demoUser.Id, transaction);

        transaction.Category.Should().Be("Auto & Transport");
        transaction.Subcategory.Should().Be("Auto Insurance");
    }

    [Fact]
    public async Task AutoCategorizeTransactionAsync_WhenPredictionIsBelowThreshold_PreservesExistingCategory()
    {
        var helper = new TestHelper();
        AddUserSettings(helper, enabled: true, minimumProbability: 101);
        AddModel(helper, ModelBytes);
        var service = CreateService(helper);
        var transaction = CreateTransaction(
            CreateAccountForPrediction(),
            "abc def ghi",
            "Original",
            amount: 1.0M,
            subcategory: "Existing"
        );

        await service.AutoCategorizeTransactionAsync(helper.demoUser.Id, transaction);

        transaction.Category.Should().Be("Original");
        transaction.Subcategory.Should().Be("Existing");
    }

    [Fact]
    public async Task AutoCategorizeTransactionAsync_WhenAccountNavigationIsMissing_UsesUnknownAccountFallback()
    {
        var helper = new TestHelper();
        AddUserSettings(helper, enabled: true, minimumProbability: 101);
        AddModel(helper, ModelBytes);
        var service = CreateService(helper);
        var transaction = new Transaction
        {
            Amount = 1.0M,
            Date = new DateOnly(2025, 1, 1),
            MerchantName = "abc def ghi",
            Category = "Original",
            Subcategory = "Existing",
            Source = TransactionSource.Manual,
            AccountID = Guid.NewGuid(),
        };

        await service.AutoCategorizeTransactionAsync(helper.demoUser.Id, transaction);

        transaction.Category.Should().Be("Original");
        transaction.Subcategory.Should().Be("Existing");
    }
    #endregion

    #region PredictUncategorizedTransactionsAsync
    [Fact]
    public async Task PredictUncategorizedTransactionsAsync_WhenModelIsMissing_ThrowsNotTrainedError()
    {
        var helper = new TestHelper();
        AddUserSettings(helper);
        var service = CreateService(helper);

        Func<Task> act = async () =>
            await service.PredictUncategorizedTransactionsAsync(helper.demoUser.Id);

        await act.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("AutoCategorizerRunNotTrainedError");
    }

    [Fact]
    public async Task PredictUncategorizedTransactionsAsync_WhenDisabled_PredictsOnlyUncategorizedTransactions()
    {
        var helper = new TestHelper();
        AddUserSettings(helper, minimumProbability: 0);
        var account = AddAccount(helper);
        var deletedAccount = AddAccount(helper, deleted: true);
        var hiddenAccount = AddAccount(helper);
        hiddenAccount.HideAccount = true;
        var uncategorized = CreateTransaction(account, "abc def ghi", null, amount: 1.0M);
        AddTransactions(
            helper,
            account,
            [
                uncategorized,
                CreateTransaction(account, "abc def ghi", "Education"),
                CreateTransaction(account, "abc def ghi", null, deleted: FixedNow),
            ]
        );
        AddTransactions(
            helper,
            deletedAccount,
            [CreateTransaction(deletedAccount, "abc def ghi", null)]
        );
        AddTransactions(
            helper,
            hiddenAccount,
            [CreateTransaction(hiddenAccount, "abc def ghi", null)]
        );
        AddModel(helper, ModelBytes);
        var service = CreateService(helper);

        var result = await service.PredictUncategorizedTransactionsAsync(helper.demoUser.Id);

        result.UncategorizedCount.Should().Be(1);
        var update = result.Updates.Should().ContainSingle().Subject;
        update.ID.Should().Be(uncategorized.ID);
        update.Category.Value.Should().Be("Auto & Transport");
        update.Subcategory.Value.Should().Be("Auto Insurance");
    }

    [Fact]
    public async Task PredictUncategorizedTransactionsAsync_WhenBelowThreshold_ReturnsNoUpdates()
    {
        var helper = new TestHelper();
        AddUserSettings(helper, minimumProbability: 101);
        var account = AddAccount(helper);
        AddTransactions(helper, account, [CreateTransaction(account, "abc def ghi", null)]);
        AddModel(helper, ModelBytes);
        var service = CreateService(helper);

        var result = await service.PredictUncategorizedTransactionsAsync(helper.demoUser.Id);

        result.UncategorizedCount.Should().Be(1);
        result.Updates.Should().BeEmpty();
    }
    #endregion

    private static AutomaticTransactionCategorizerService CreateService(TestHelper helper)
    {
        var nowProvider = new Mock<INowProvider>();
        nowProvider.SetupGet(provider => provider.Now).Returns(FixedNow);

        return new AutomaticTransactionCategorizerService(
            Mock.Of<ILogger<IAutomaticTransactionCategorizerService>>(),
            helper.UserDataContext,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>()
        );
    }

    private static UserSettings AddUserSettings(
        TestHelper helper,
        bool enabled = false,
        int minimumProbability = 70
    )
    {
        var settings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            EnableAutoCategorizer = enabled,
            AutoCategorizerMinimumProbabilityPercentage = minimumProbability,
        };
        helper.demoUser.UserSettings = settings;
        helper.UserDataContext.UserSettings.Add(settings);
        helper.UserDataContext.SaveChanges();
        return settings;
    }

    private static void AddModel(TestHelper helper, byte[] data)
    {
        helper.UserDataContext.AutoCategorizerModels.Add(
            new AutoCategorizerModel { UserID = helper.demoUser.Id, Data = data }
        );
        helper.UserDataContext.SaveChanges();
    }

    private static Account AddAccount(TestHelper helper, bool deleted = false)
    {
        var account = new Account
        {
            Name = "Training Account",
            InstitutionID = Guid.NewGuid(),
            UserID = helper.demoUser.Id,
            Deleted = deleted ? FixedNow : null,
        };
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.SaveChanges();
        return account;
    }

    private static void AddTransactions(
        TestHelper helper,
        Account account,
        IEnumerable<Transaction> transactions
    )
    {
        foreach (var transaction in transactions)
        {
            transaction.Account = account;
            transaction.AccountID = account.ID;
        }

        helper.UserDataContext.Transactions.AddRange(transactions);
        helper.UserDataContext.SaveChanges();
    }

    private static Transaction CreateTransaction(
        Account account,
        string? merchantName,
        string? category,
        string? subcategory = null,
        decimal amount = 10,
        DateOnly? date = null,
        DateTime? deleted = null
    )
    {
        return new Transaction
        {
            Amount = amount,
            Date = date ?? new DateOnly(2025, 1, 1),
            Category = category,
            Subcategory = subcategory,
            MerchantName = merchantName,
            Deleted = deleted,
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
    }

    private static List<Transaction> CreateTrainingTransactions(Account account)
    {
        return
        [
            CreateTransaction(
                account,
                "abc def ghi",
                "Auto Insurance",
                amount: 1.0M,
                date: new DateOnly(2025, 1, 1)
            ),
            CreateTransaction(
                account,
                "jkl mno pqr",
                "Gas & Fuel",
                amount: 37.76M,
                date: new DateOnly(2025, 1, 2)
            ),
            CreateTransaction(
                account,
                "stu wv xyz",
                "Education",
                amount: 10000.00M,
                date: new DateOnly(2025, 1, 3)
            ),
            CreateTransaction(
                account,
                "xyz a bc",
                "Entertainment",
                amount: 1.05M,
                date: new DateOnly(2025, 1, 4)
            ),
            CreateTransaction(
                account,
                "abc x a g",
                "Auto Payment",
                amount: 10.0M,
                date: new DateOnly(2025, 1, 5)
            ),
            CreateTransaction(
                account,
                "bg xyz a bc",
                "Books",
                amount: 1.0M,
                date: new DateOnly(2025, 1, 6)
            ),
            CreateTransaction(
                account,
                "jkl mno pqr",
                "Mobile Phone",
                amount: 124.86M,
                date: new DateOnly(2025, 1, 7)
            ),
        ];
    }

    private static Account CreateAccountForPrediction()
    {
        return new Account
        {
            Name = "Categorizer Account",
            InstitutionID = Guid.NewGuid(),
            UserID = Guid.NewGuid(),
        };
    }

    private static byte[] CreateModel()
    {
        return AutomaticTransactionCategorizerHelper.Train(
            CreateTrainingTransactions(CreateAccountForPrediction())
        );
    }
}
