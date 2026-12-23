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
