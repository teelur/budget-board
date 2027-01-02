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
public class NotificationActivityServiceTests
{
    [Fact]
    public async Task CompleteAsync_WhenBudgetAndLargeTransactionThresholdsAreCrossed_DispatchesOneSummaryPerType()
    {
        var helper = new TestHelper();
        var today = new DateOnly(2026, 11, 12);
        var settings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            BudgetWarningThreshold = 80,
            LargeTransactionThreshold = 40,
            Currency = "USD",
            DecimalPlaces = 2,
            Language = "en-us",
            DateFormat = "YYYY-MM-DD",
        };
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.UserSettings.Add(settings);
        helper.UserDataContext.Accounts.Add(account);
        await helper.UserDataContext.SaveChangesAsync();

        var budgetService = new Mock<IBudgetService>();
        budgetService
            .Setup(service => service.ReadBudgetsAsync(helper.demoUser.Id, It.IsAny<DateOnly>()))
            .ReturnsAsync(
                (IReadOnlyList<IBudgetResponse>)
                [
                    new BudgetResponse(
                        new Budget
                        {
                            ID = Guid.NewGuid(),
                            Month = new DateOnly(today.Year, today.Month, 1),
                            Category = "Food",
                            Limit = 100,
                            UserID = helper.demoUser.Id,
                        }
                    ),
                ]
            );
        var categoryService = new Mock<ITransactionCategoryService>();
        categoryService
            .Setup(service => service.ReadTransactionCategoriesAsync(helper.demoUser.Id))
            .ReturnsAsync(
                (IReadOnlyList<ITransactionCategoryResponse>)
                [
                    new CategoryResponse(
                        new TransactionCategoryBase
                        {
                            Value = "Food",
                            Parent = string.Empty,
                            CategoryType = TransactionCategoryTypes.Expense,
                        }
                    ),
                ]
            );
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(today);
        var dispatcher = new Mock<INotificationDispatcher>();
        SetupActivitySubscriptions(
            dispatcher,
            helper.demoUser.Id,
            NotificationEventTypes.BudgetWarning,
            NotificationEventTypes.TransactionsAdded,
            NotificationEventTypes.TransactionsNeedCategorization,
            NotificationEventTypes.LargeTransactionsAdded
        );
        var notifications = new List<NotificationEvent>();
        dispatcher
            .Setup(service => service.DispatchAsync(It.IsAny<NotificationEvent>()))
            .Callback<NotificationEvent>(notification => notifications.Add(notification))
            .Returns(Task.CompletedTask);
        var service = new NotificationActivityService(
            helper.UserDataContext,
            budgetService.Object,
            categoryService.Object,
            dispatcher.Object,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<NotificationActivityService>>()
        );

        await using var scope = await service.BeginAsync(helper.demoUser.Id);
        var createdTransactions = new List<Transaction>();
        foreach (
            var (amount, merchantName, category, subcategory) in new (
                decimal Amount,
                string? MerchantName,
                string? Category,
                string? Subcategory
            )[]
            {
                (-45m, "Market", "Food", "Groceries"),
                (-40m, "Cafe", "Food", "Restaurants"),
                (12m, null, null, null),
            }
        )
        {
            var transaction = new Transaction
            {
                Amount = amount,
                Date = today,
                Category = category,
                Subcategory = subcategory,
                MerchantName = merchantName,
                Source = TransactionSource.Manual,
                AccountID = account.ID,
                Account = account,
            };
            helper.UserDataContext.Transactions.Add(transaction);
            await helper.UserDataContext.SaveChangesAsync();
            await service.TrackTransactionCreatedAsync(helper.demoUser.Id, transaction);
            createdTransactions.Add(transaction);
        }

        createdTransactions[0].Subcategory = "Rule applied";
        await helper.UserDataContext.SaveChangesAsync();
        await scope.CompleteAsync();

        dispatcher.Verify(
            item => item.DispatchAsync(
                It.Is<NotificationEvent>(notification =>
                    notification.Type == NotificationEventTypes.BudgetWarning
                )
            ),
            Times.Once
        );
        dispatcher.Verify(
            item => item.DispatchAsync(
                It.Is<NotificationEvent>(notification =>
                    notification.Type == NotificationEventTypes.TransactionsAdded
                )
            ),
            Times.Once
        );
        dispatcher.Verify(
            item => item.DispatchAsync(
                It.Is<NotificationEvent>(notification =>
                    notification.Type == NotificationEventTypes.TransactionsNeedCategorization
                )
            ),
            Times.Once
        );
        dispatcher.Verify(
            item => item.DispatchAsync(
                It.Is<NotificationEvent>(notification =>
                    notification.Type == NotificationEventTypes.LargeTransactionsAdded
                )
            ),
            Times.Once
        );
        notifications
            .Single(notification => notification.Type == NotificationEventTypes.TransactionsAdded)
            .FinancialDetails.Should()
            .Be(
                string.Join(
                    Environment.NewLine,
                    "NotificationTransactionDetail [2026-11-12, Market, Food: Rule applied, -$45.00]",
                    "NotificationTransactionDetail [2026-11-12, Cafe, Food: Restaurants, -$40.00]",
                    "NotificationTransactionDetail [2026-11-12, NotificationUnknownMerchant, NotificationUncategorized, +$12.00]"
                )
            );
        var transactionNotification = notifications.Single(notification =>
            notification.Type == NotificationEventTypes.TransactionsAdded
        );
        transactionNotification.TransactionSummary.Should().NotBeNull();
        transactionNotification
            .TransactionSummary!.Items.Should()
            .HaveCount(3)
            .And.SatisfyRespectively(
                item =>
                {
                    item.Merchant.Should().Be("Market");
                    item.Category.Should().Be("Food: Rule applied");
                    item.Amount.Should().Be(-45m);
                },
                item =>
                {
                    item.Merchant.Should().Be("Cafe");
                    item.Category.Should().Be("Food: Restaurants");
                    item.Amount.Should().Be(-40m);
                },
                item =>
                {
                    item.Merchant.Should().Be("NotificationUnknownMerchant");
                    item.Category.Should().Be("NotificationUncategorized");
                    item.Amount.Should().Be(12m);
                }
            );
        transactionNotification.TransactionSummary.OmittedCount.Should().Be(0);
        notifications
            .Single(notification =>
                notification.Type == NotificationEventTypes.TransactionsNeedCategorization
            )
            .FinancialDetails.Should()
            .Be(
                "NotificationTransactionDetail [2026-11-12, NotificationUnknownMerchant, NotificationUncategorized, +$12.00]"
            );
    }

    [Fact]
    public async Task BeginAsync_WhenNoActivityEventsAreSubscribed_SkipsActivityWork()
    {
        var helper = new TestHelper();
        var budgetService = new Mock<IBudgetService>();
        budgetService
            .Setup(service => service.ReadBudgetsAsync(helper.demoUser.Id, It.IsAny<DateOnly>()))
            .ReturnsAsync((IReadOnlyList<IBudgetResponse>)[]);
        var categoryService = new Mock<ITransactionCategoryService>();
        categoryService
            .Setup(service => service.ReadTransactionCategoriesAsync(helper.demoUser.Id))
            .ReturnsAsync((IReadOnlyList<ITransactionCategoryResponse>)[]);
        var dispatcher = new Mock<INotificationDispatcher>();
        SetupActivitySubscriptions(dispatcher, helper.demoUser.Id);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(new DateOnly(2026, 11, 12));
        var service = new NotificationActivityService(
            helper.UserDataContext,
            budgetService.Object,
            categoryService.Object,
            dispatcher.Object,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<NotificationActivityService>>()
        );

        await using var scope = await service.BeginAsync(helper.demoUser.Id);
        await service.TrackTransactionCreatedAsync(
            helper.demoUser.Id,
            new Transaction
            {
                Amount = -25,
                Date = new DateOnly(2026, 11, 12),
                Source = TransactionSource.Manual,
                AccountID = Guid.NewGuid(),
            }
        );
        await scope.CompleteAsync();

        budgetService.Verify(
            item => item.ReadBudgetsAsync(helper.demoUser.Id, It.IsAny<DateOnly>()),
            Times.Never
        );
        categoryService.Verify(
            item => item.ReadTransactionCategoriesAsync(helper.demoUser.Id),
            Times.Never
        );
        dispatcher.Verify(item => item.DispatchAsync(It.IsAny<NotificationEvent>()), Times.Never);
    }

    [Fact]
    public async Task ActivityTracking_WhenDestinationQueryFails_SkipsNotificationWork()
    {
        var helper = new TestHelper();
        var budgetService = new Mock<IBudgetService>();
        var categoryService = new Mock<ITransactionCategoryService>();
        var dispatcher = new Mock<INotificationDispatcher>();
        dispatcher
            .Setup(service =>
                service.GetEnabledEventTypesAsync(
                    helper.demoUser.Id,
                    It.IsAny<IReadOnlyCollection<string>>()
                )
            )
            .ThrowsAsync(new InvalidOperationException("Notification database unavailable"));
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(new DateOnly(2026, 11, 12));
        var service = new NotificationActivityService(
            helper.UserDataContext,
            budgetService.Object,
            categoryService.Object,
            dispatcher.Object,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<NotificationActivityService>>()
        );

        await using (var scope = await service.BeginAsync(helper.demoUser.Id))
        {
            await service.TrackBudgetMonthAsync(
                helper.demoUser.Id,
                new DateOnly(2026, 11, 12)
            );
            await service.TrackTransactionCreatedAsync(
                helper.demoUser.Id,
                new Transaction
                {
                    ID = Guid.NewGuid(),
                    Amount = -25,
                    Date = new DateOnly(2026, 11, 12),
                    Source = TransactionSource.Manual,
                    AccountID = Guid.NewGuid(),
                }
            );
        }

        await service.TrackTransactionCreatedAsync(
            helper.demoUser.Id,
            new Transaction
            {
                ID = Guid.NewGuid(),
                Amount = -25,
                Date = new DateOnly(2026, 11, 12),
                Source = TransactionSource.Manual,
                AccountID = Guid.NewGuid(),
            }
        );

        budgetService.Verify(
            item => item.ReadBudgetsAsync(helper.demoUser.Id, It.IsAny<DateOnly>()),
            Times.Never
        );
        categoryService.Verify(
            item => item.ReadTransactionCategoriesAsync(helper.demoUser.Id),
            Times.Never
        );
        dispatcher.Verify(
            item =>
                item.GetEnabledEventTypesAsync(
                    helper.demoUser.Id,
                    It.IsAny<IReadOnlyCollection<string>>()
                ),
            Times.Exactly(2)
        );
        dispatcher.Verify(item => item.DispatchAsync(It.IsAny<NotificationEvent>()), Times.Never);
    }

    [Fact]
    public async Task CompleteAsync_WhenHiddenAccountTransactionIsAdded_DoesNotDispatchTransactionActivity()
    {
        var helper = new TestHelper();
        var today = new DateOnly(2026, 11, 12);
        var settings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            LargeTransactionThreshold = 1,
        };
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        account.HideTransactions = true;
        helper.UserDataContext.UserSettings.Add(settings);
        helper.UserDataContext.Accounts.Add(account);
        await helper.UserDataContext.SaveChangesAsync();

        var budgetService = new Mock<IBudgetService>();
        budgetService
            .Setup(service => service.ReadBudgetsAsync(helper.demoUser.Id, It.IsAny<DateOnly>()))
            .ReturnsAsync((IReadOnlyList<IBudgetResponse>)[]);
        var categoryService = new Mock<ITransactionCategoryService>();
        categoryService
            .Setup(service => service.ReadTransactionCategoriesAsync(helper.demoUser.Id))
            .ReturnsAsync((IReadOnlyList<ITransactionCategoryResponse>)[]);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(today);
        var dispatcher = new Mock<INotificationDispatcher>();
        SetupActivitySubscriptions(
            dispatcher,
            helper.demoUser.Id,
            NotificationEventTypes.TransactionsAdded,
            NotificationEventTypes.TransactionsNeedCategorization,
            NotificationEventTypes.LargeTransactionsAdded
        );
        dispatcher
            .Setup(service => service.DispatchAsync(It.IsAny<NotificationEvent>()))
            .Returns(Task.CompletedTask);
        var service = new NotificationActivityService(
            helper.UserDataContext,
            budgetService.Object,
            categoryService.Object,
            dispatcher.Object,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<NotificationActivityService>>()
        );

        await using var scope = await service.BeginAsync(helper.demoUser.Id);
        var transaction = new Transaction
        {
            Amount = -500,
            Date = today,
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        helper.UserDataContext.Transactions.Add(transaction);
        await helper.UserDataContext.SaveChangesAsync();
        await service.TrackTransactionCreatedAsync(helper.demoUser.Id, transaction);
        await scope.CompleteAsync();

        dispatcher.Verify(
            item => item.DispatchAsync(It.IsAny<NotificationEvent>()),
            Times.Never
        );
    }

    [Fact]
    public async Task CompleteAsync_WhenOnlyTransfersWereAdded_DoesNotDispatchTransactionActivity()
    {
        var helper = new TestHelper();
        var today = new DateOnly(2026, 11, 12);
        var settings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            LargeTransactionThreshold = 1,
        };
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.UserSettings.Add(settings);
        helper.UserDataContext.Accounts.Add(account);
        await helper.UserDataContext.SaveChangesAsync();

        var budgetService = new Mock<IBudgetService>();
        budgetService
            .Setup(service => service.ReadBudgetsAsync(helper.demoUser.Id, It.IsAny<DateOnly>()))
            .ReturnsAsync((IReadOnlyList<IBudgetResponse>)[]);
        var categoryService = new Mock<ITransactionCategoryService>();
        categoryService
            .Setup(service => service.ReadTransactionCategoriesAsync(helper.demoUser.Id))
            .ReturnsAsync((IReadOnlyList<ITransactionCategoryResponse>)[]);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(today);
        var dispatcher = new Mock<INotificationDispatcher>();
        SetupActivitySubscriptions(
            dispatcher,
            helper.demoUser.Id,
            NotificationEventTypes.TransactionsAdded,
            NotificationEventTypes.TransactionsNeedCategorization,
            NotificationEventTypes.LargeTransactionsAdded
        );
        dispatcher
            .Setup(service => service.DispatchAsync(It.IsAny<NotificationEvent>()))
            .Returns(Task.CompletedTask);
        var service = new NotificationActivityService(
            helper.UserDataContext,
            budgetService.Object,
            categoryService.Object,
            dispatcher.Object,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<NotificationActivityService>>()
        );

        await using var scope = await service.BeginAsync(helper.demoUser.Id);
        var transaction = new Transaction
        {
            Amount = -500,
            Date = today,
            Category = TransactionCategoriesConstants.TransferCategory,
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        helper.UserDataContext.Transactions.Add(transaction);
        await helper.UserDataContext.SaveChangesAsync();
        await service.TrackTransactionCreatedAsync(helper.demoUser.Id, transaction);
        await scope.CompleteAsync();

        dispatcher.Verify(
            item => item.DispatchAsync(
                It.Is<NotificationEvent>(notification =>
                    notification.Type == NotificationEventTypes.TransactionsAdded
                    || notification.Type == NotificationEventTypes.LargeTransactionsAdded
                )
            ),
            Times.Never
        );
    }

    [Fact]
    public async Task CompleteAsync_WhenBackdatedTransactionCrossesBudgetThreshold_DispatchesHistoricalMonthWarning()
    {
        var helper = new TestHelper();
        var today = new DateOnly(2026, 11, 12);
        var transactionDate = new DateOnly(2026, 10, 12);
        var settings = new UserSettings
        {
            UserID = helper.demoUser.Id,
            BudgetWarningThreshold = 80,
        };
        var account = new AccountFaker(helper.demoUser.Id).Generate();
        helper.UserDataContext.UserSettings.Add(settings);
        helper.UserDataContext.Accounts.Add(account);
        helper.UserDataContext.Transactions.Add(
            new Transaction
            {
                Amount = -50,
                Date = transactionDate,
                Category = "Food",
                Source = TransactionSource.Manual,
                AccountID = account.ID,
                Account = account,
            }
        );
        await helper.UserDataContext.SaveChangesAsync();

        var budgetService = new Mock<IBudgetService>();
        budgetService
            .Setup(service => service.ReadBudgetsAsync(helper.demoUser.Id, It.IsAny<DateOnly>()))
            .ReturnsAsync(
                (IReadOnlyList<IBudgetResponse>)
                [
                    new BudgetResponse(
                        new Budget
                        {
                            ID = Guid.NewGuid(),
                            Month = new DateOnly(2026, 10, 1),
                            Category = "Food",
                            Limit = 100,
                            UserID = helper.demoUser.Id,
                        }
                    ),
                ]
            );
        var categoryService = new Mock<ITransactionCategoryService>();
        categoryService
            .Setup(service => service.ReadTransactionCategoriesAsync(helper.demoUser.Id))
            .ReturnsAsync(
                (IReadOnlyList<ITransactionCategoryResponse>)
                [
                    new CategoryResponse(
                        new TransactionCategoryBase
                        {
                            Value = "Food",
                            Parent = string.Empty,
                            CategoryType = TransactionCategoryTypes.Expense,
                        }
                    ),
                ]
            );
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(today);
        var dispatcher = new Mock<INotificationDispatcher>();
        SetupActivitySubscriptions(
            dispatcher,
            helper.demoUser.Id,
            NotificationEventTypes.BudgetWarning
        );
        dispatcher
            .Setup(service => service.DispatchAsync(It.IsAny<NotificationEvent>()))
            .Returns(Task.CompletedTask);
        var service = new NotificationActivityService(
            helper.UserDataContext,
            budgetService.Object,
            categoryService.Object,
            dispatcher.Object,
            nowProvider.Object,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            Mock.Of<ILogger<NotificationActivityService>>()
        );

        await using var scope = await service.BeginAsync(helper.demoUser.Id);
        await service.TrackBudgetMonthAsync(helper.demoUser.Id, transactionDate);
        var transaction = new Transaction
        {
            Amount = -40,
            Date = transactionDate,
            Category = "Food",
            Source = TransactionSource.Manual,
            AccountID = account.ID,
            Account = account,
        };
        helper.UserDataContext.Transactions.Add(transaction);
        await helper.UserDataContext.SaveChangesAsync();
        await service.TrackTransactionCreatedAsync(helper.demoUser.Id, transaction);
        await scope.CompleteAsync();

        dispatcher.Verify(
            item => item.DispatchAsync(
                It.Is<NotificationEvent>(notification =>
                    notification.Type == NotificationEventTypes.BudgetWarning
                )
            ),
            Times.Once
        );
    }

    private static readonly DateOnly Today = new(2026, 11, 12);

    [Fact]
    public async Task BeginAsync_WhenNestedForTheSameUser_OnlyTheOuterScopeDispatches()
    {
        var fixture = new ActivityFixture(NotificationEventTypes.TransactionsAdded);
        await using var outer = await fixture.Service.BeginAsync(fixture.UserId);
        var inner = await fixture.Service.BeginAsync(fixture.UserId);
        await fixture.Service.TrackTransactionCreatedAsync(fixture.UserId, fixture.Transaction());

        await inner.CompleteAsync();
        fixture.Notifications.Should().BeEmpty();

        await outer.CompleteAsync();
        await outer.CompleteAsync();
        fixture.Notifications.Should().ContainSingle();
    }

    [Fact]
    public async Task ActivityTracking_WhenBudgetSnapshotsFail_StillCompletes()
    {
        var fixture = new ActivityFixture(NotificationEventTypes.BudgetWarning);
        fixture
            .Budgets.SetupSequence(s => s.ReadBudgetsAsync(fixture.UserId, It.IsAny<DateOnly>()))
            .ThrowsAsync(new InvalidOperationException())
            .ThrowsAsync(new InvalidOperationException())
            .ReturnsAsync((IReadOnlyList<IBudgetResponse>)[])
            .ThrowsAsync(new InvalidOperationException());

        // The current month fails at the start and the earlier month fails when tracked.
        await using var scope = await fixture.Service.BeginAsync(fixture.UserId);
        await fixture.Service.TrackBudgetMonthAsync(fixture.UserId, Today.AddMonths(-1));
        // The next month is captured, then fails when the scope completes.
        await fixture.Service.TrackBudgetMonthAsync(fixture.UserId, Today.AddMonths(1));
        await fixture.Service.TrackBudgetMonthAsync(fixture.UserId, Today.AddMonths(1));
        await scope.CompleteAsync();

        fixture.Notifications.Should().BeEmpty();
        fixture.Budgets.Verify(
            s => s.ReadBudgetsAsync(fixture.UserId, It.IsAny<DateOnly>()),
            Times.Exactly(4)
        );
    }

    [Fact]
    public async Task TrackBudgetMonthAsync_WithoutAScope_ReadsNothing()
    {
        var fixture = new ActivityFixture(NotificationEventTypes.BudgetWarning);

        await fixture.Service.TrackBudgetMonthAsync(fixture.UserId, Today);

        fixture.Budgets.Verify(
            s => s.ReadBudgetsAsync(fixture.UserId, It.IsAny<DateOnly>()),
            Times.Never
        );
    }

    [Fact]
    public async Task TrackTransactionCreatedAsync_WithoutAScope_DispatchesImmediately()
    {
        var fixture = new ActivityFixture(NotificationEventTypes.TransactionsAdded);

        await fixture.Service.TrackTransactionCreatedAsync(fixture.UserId, fixture.Transaction());

        fixture
            .Notifications.Select(n => n.Type)
            .Should()
            .Equal(NotificationEventTypes.TransactionsAdded);
    }

    [Fact]
    public async Task CompleteAsync_WhenBuildingTransactionEventsFails_DoesNotThrow()
    {
        var fixture = new ActivityFixture(NotificationEventTypes.TransactionsAdded);
        // A language that is not a culture name makes the summary fail.
        fixture.Helper.UserDataContext.UserSettings.Add(
            new UserSettings { UserID = fixture.UserId, Language = "not a culture!" }
        );
        await fixture.Helper.UserDataContext.SaveChangesAsync();
        await using var scope = await fixture.Service.BeginAsync(fixture.UserId);
        await fixture.Service.TrackTransactionCreatedAsync(fixture.UserId, fixture.Transaction());

        var complete = () => scope.CompleteAsync();

        await complete.Should().NotThrowAsync();
        fixture.Notifications.Should().BeEmpty();
    }

    [Fact]
    public async Task TrackTransactionCreatedAsync_WhenDeliveryFails_DoesNotThrow()
    {
        var fixture = new ActivityFixture(NotificationEventTypes.TransactionsAdded);
        fixture
            .Dispatcher.Setup(d => d.DispatchAsync(It.IsAny<NotificationEvent>()))
            .ThrowsAsync(new HttpRequestException());

        var track = () =>
            fixture.Service.TrackTransactionCreatedAsync(fixture.UserId, fixture.Transaction());

        await track.Should().NotThrowAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1000)]
    public async Task TrackTransactionCreatedAsync_WhenNothingIsLarge_SendsNoLargeEvent(
        int? threshold
    )
    {
        var fixture = new ActivityFixture(NotificationEventTypes.TransactionsAdded);
        fixture.Helper.UserDataContext.UserSettings.Add(
            new UserSettings { UserID = fixture.UserId, LargeTransactionThreshold = threshold }
        );
        await fixture.Helper.UserDataContext.SaveChangesAsync();

        await fixture.Service.TrackTransactionCreatedAsync(fixture.UserId, fixture.Transaction());

        fixture
            .Notifications.Select(n => n.Type)
            .Should()
            .NotContain(NotificationEventTypes.LargeTransactionsAdded);
    }

    [Fact]
    public async Task CompleteAsync_SummarizesLongBatchesAndPartialCategories()
    {
        var fixture = new ActivityFixture(NotificationEventTypes.TransactionsAdded);
        await using var scope = await fixture.Service.BeginAsync(fixture.UserId);
        (string? Category, string? Subcategory)[] categories =
        [
            ("Food", null),
            (null, "Groceries"),
            ("Food", "food"),
        ];
        for (var i = 0; i < 11; i++)
        {
            var transaction = fixture.Transaction();
            (transaction.Category, transaction.Subcategory) =
                i < categories.Length ? categories[i] : ("Food", null);
            await fixture.Service.TrackTransactionCreatedAsync(fixture.UserId, transaction);
        }

        await scope.CompleteAsync();

        var added = fixture.Notifications.Single(n =>
            n.Type == NotificationEventTypes.TransactionsAdded
        );
        added.TransactionSummary!.OmittedCount.Should().Be(1);
        added
            .TransactionSummary.Items.Take(3)
            .Select(item => item.Category)
            .Should()
            .Equal("Food", "Groceries", "Food");
        added.FinancialDetails.Should().Contain("NotificationMoreTransactions [1]");
    }

    [Fact]
    public async Task CompleteAsync_AfterTheOutcomeIsCaptured_DoesNotReadTheBudgetsAgain()
    {
        var fixture = new ActivityFixture(NotificationEventTypes.BudgetWarning);
        fixture
            .Budgets.Setup(b => b.ReadBudgetsAsync(fixture.UserId, It.IsAny<DateOnly>()))
            .ReturnsAsync((IReadOnlyList<IBudgetResponse>)[]);
        var scope = await fixture.Service.BeginAsync(fixture.UserId);

        await scope.CaptureOutcomeAsync();
        await scope.DisposeAsync();

        // Once before the change and once after it.
        fixture.Budgets.Verify(
            b => b.ReadBudgetsAsync(fixture.UserId, It.IsAny<DateOnly>()),
            Times.Exactly(2)
        );
    }

    private sealed class ActivityFixture
    {
        public TestHelper Helper { get; } = new();
        public Mock<IBudgetService> Budgets { get; } = new();
        public Mock<INotificationDispatcher> Dispatcher { get; } = new();
        public List<NotificationEvent> Notifications { get; } = [];
        public NotificationActivityService Service { get; }
        public Guid UserId => Helper.demoUser.Id;

        private readonly Account account;

        public ActivityFixture(params string[] subscriptions)
        {
            account = new AccountFaker(UserId).Generate();
            account.HideTransactions = false;

            var categories = new Mock<ITransactionCategoryService>();
            categories
                .Setup(s => s.ReadTransactionCategoriesAsync(UserId))
                .ReturnsAsync((IReadOnlyList<ITransactionCategoryResponse>)[]);
            var nowProvider = new Mock<INowProvider>();
            nowProvider.Setup(p => p.Today).Returns(Today);
            SetupActivitySubscriptions(Dispatcher, UserId, subscriptions);
            Dispatcher
                .Setup(d => d.DispatchAsync(It.IsAny<NotificationEvent>()))
                .Callback<NotificationEvent>(Notifications.Add)
                .Returns(Task.CompletedTask);

            Service = new NotificationActivityService(
                Helper.UserDataContext,
                Budgets.Object,
                categories.Object,
                Dispatcher.Object,
                nowProvider.Object,
                TestHelper.CreateMockLocalizer<ResponseStrings>(),
                TestHelper.CreateMockLocalizer<LogStrings>(),
                Mock.Of<ILogger<NotificationActivityService>>()
            );
        }

        public Transaction Transaction() =>
            new()
            {
                ID = Guid.NewGuid(),
                Amount = -25,
                Date = Today,
                Category = "Food",
                Source = TransactionSource.Manual,
                AccountID = account.ID,
                Account = account,
            };
    }

    private static void SetupActivitySubscriptions(
        Mock<INotificationDispatcher> dispatcher,
        Guid userId,
        params string[] subscribedEventTypes
    )
    {
        var subscribedEvents = subscribedEventTypes.ToHashSet(StringComparer.Ordinal);
        dispatcher
            .Setup(service =>
                service.GetEnabledEventTypesAsync(
                    userId,
                    It.IsAny<IReadOnlyCollection<string>>()
                )
            )
            .Returns(
                (Guid _, IReadOnlyCollection<string> requestedEventTypes) =>
                    Task.FromResult<IReadOnlySet<string>>(
                        requestedEventTypes
                            .Where(subscribedEvents.Contains)
                            .ToHashSet(StringComparer.Ordinal)
                    )
            );
    }
}
