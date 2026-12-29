using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

public class RecurringReminderNotificationServiceTests
{
    [Fact]
    public async Task CheckAfterSyncAsync_WhenOccurrenceMatchesLeadTime_NotifiesOncePerLocalDay()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new UserDataContext(options);
        await context.Database.EnsureCreatedAsync();

        var user = new ApplicationUserFaker().Generate();
        const int leadTimeDays = 5;
        var today = new DateOnly(2026, 11, 29);
        context.Users.Add(user);
        context.UserSettings.Add(
            new UserSettings { UserID = user.Id, RecurringReminderLeadTimeDays = leadTimeDays }
        );
        await context.SaveChangesAsync();

        var recurringRuleService = new Mock<IRecurringRuleService>();
        recurringRuleService
            .Setup(service =>
                service.ReadExpectedPaymentsAsync(
                    user.Id,
                    It.IsAny<DateOnly>(),
                    It.IsAny<DateOnly>()
                )
            )
            .Returns<Guid, DateOnly, DateOnly>(
                (_, _, _) =>
                    Task.FromResult<IReadOnlyList<RecurringForecastOccurrenceResponse>>(
                        [
                            new RecurringForecastOccurrenceResponse
                            {
                                RuleID = Guid.NewGuid(),
                                Date = today.AddDays(leadTimeDays),
                                Amount = -25,
                                MerchantName = "Electric bill",
                            },
                        ]
                    )
            );
        var dispatcher = new Mock<INotificationDispatcher>();
        dispatcher
            .Setup(service =>
                service.HasEnabledDeliveryAsync(
                    user.Id,
                    NotificationEventTypes.RecurringReminder
                )
            )
            .ReturnsAsync(true);
        dispatcher
            .Setup(service => service.DispatchAsync(It.IsAny<NotificationEvent>()))
            .Returns(Task.CompletedTask);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(() => today);
        var service = CreateService(
            context,
            recurringRuleService.Object,
            dispatcher.Object,
            nowProvider.Object
        );

        await service.CheckAfterSyncAsync(user.Id);
        await service.CheckAfterSyncAsync(user.Id);
        today = today.AddDays(1);
        await service.CheckAfterSyncAsync(user.Id);

        dispatcher.Verify(
            item =>
                item.DispatchAsync(
                    It.Is<NotificationEvent>(notification =>
                        notification.UserId == user.Id
                        && notification.Type == NotificationEventTypes.RecurringReminder
                        && notification.FinancialDetails!.Contains("Electric bill")
                    )
                ),
            Times.Exactly(2)
        );
        var lastReminderDate = await context.ApplicationUsers
            .Where(applicationUser => applicationUser.Id == user.Id)
            .Select(applicationUser => applicationUser.LastRecurringReminderDate)
            .SingleAsync();
        lastReminderDate.Should().Be(today);
    }

    [Fact]
    public async Task CheckAfterSyncAsync_WhenNoOccurrenceMatches_DoesNotClaimTheDay()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new UserDataContext(options);
        await context.Database.EnsureCreatedAsync();

        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        context.UserSettings.Add(new UserSettings { UserID = user.Id });
        await context.SaveChangesAsync();

        var recurringRuleService = new Mock<IRecurringRuleService>();
        recurringRuleService
            .Setup(service =>
                service.ReadExpectedPaymentsAsync(
                    user.Id,
                    It.IsAny<DateOnly>(),
                    It.IsAny<DateOnly>()
                )
            )
            .ReturnsAsync((IReadOnlyList<RecurringForecastOccurrenceResponse>)[]);
        var dispatcher = new Mock<INotificationDispatcher>();
        var today = new DateOnly(2026, 11, 29);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(today);
        var service = CreateService(
            context,
            recurringRuleService.Object,
            dispatcher.Object,
            nowProvider.Object
        );

        await service.CheckAfterSyncAsync(user.Id);

        var lastReminderDate = await context.ApplicationUsers
            .Where(applicationUser => applicationUser.Id == user.Id)
            .Select(applicationUser => applicationUser.LastRecurringReminderDate)
            .SingleAsync();
        lastReminderDate.Should().BeNull();
        dispatcher.Verify(
            item => item.DispatchAsync(It.IsAny<NotificationEvent>()),
            Times.Never
        );
    }

    [Fact]
    public async Task CheckAfterSyncAsync_WhenNoDestinationSubscribes_DoesNotClaimTheDay()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new UserDataContext(options);
        await context.Database.EnsureCreatedAsync();

        var user = new ApplicationUserFaker().Generate();
        const int leadTimeDays = 5;
        var today = new DateOnly(2026, 11, 29);
        context.Users.Add(user);
        context.UserSettings.Add(
            new UserSettings { UserID = user.Id, RecurringReminderLeadTimeDays = leadTimeDays }
        );
        await context.SaveChangesAsync();

        var recurringRuleService = new Mock<IRecurringRuleService>();
        recurringRuleService
            .Setup(service =>
                service.ReadExpectedPaymentsAsync(
                    user.Id,
                    It.IsAny<DateOnly>(),
                    It.IsAny<DateOnly>()
                )
            )
            .ReturnsAsync(
                (IReadOnlyList<RecurringForecastOccurrenceResponse>)
                [
                    new()
                    {
                        RuleID = Guid.NewGuid(),
                        Date = today.AddDays(leadTimeDays),
                        Amount = -25,
                        MerchantName = "Electric bill",
                    },
                ]
            );
        var dispatcher = new Mock<INotificationDispatcher>();
        dispatcher
            .Setup(service =>
                service.HasEnabledDeliveryAsync(
                    user.Id,
                    NotificationEventTypes.RecurringReminder
                )
            )
            .ReturnsAsync(false);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(today);
        var service = CreateService(
            context,
            recurringRuleService.Object,
            dispatcher.Object,
            nowProvider.Object
        );

        await service.CheckAfterSyncAsync(user.Id);

        var lastReminderDate = await context.ApplicationUsers
            .Where(applicationUser => applicationUser.Id == user.Id)
            .Select(applicationUser => applicationUser.LastRecurringReminderDate)
            .SingleAsync();
        lastReminderDate.Should().BeNull();
        dispatcher.Verify(
            item => item.DispatchAsync(It.IsAny<NotificationEvent>()),
            Times.Never
        );
    }

    [Theory]
    // The first reminder covers everything up to the lead time.
    [InlineData(null, null, 0, 5)]
    // Synced yesterday: only the newly reached day.
    [InlineData(-1, 4, 5, 5)]
    // No sync for ten days: every day since, including payments that are already due.
    [InlineData(-10, -5, -4, 5)]
    // The lead time was longer or shorter for the last reminder.
    [InlineData(-1, 9, null, null)]
    [InlineData(-1, 1, 2, 5)]
    // Reminders sent before the covered date was recorded.
    [InlineData(-3, null, 3, 5)]
    // Already reminded today.
    [InlineData(0, 5, null, null)]
    public async Task CheckAfterSyncAsync_ShouldCoverEveryDueDateSinceTheLastReminder(
        int? lastReminder,
        int? coveredThrough,
        int? expectedStart,
        int? expectedEnd
    )
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<UserDataContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new UserDataContext(options);
        await context.Database.EnsureCreatedAsync();

        const int leadTimeDays = 5;
        var today = new DateOnly(2026, 11, 29);
        var user = new ApplicationUserFaker().Generate();
        user.LastRecurringReminderDate = ToDate(lastReminder);
        user.RecurringRemindersCoveredThrough = ToDate(coveredThrough);
        context.Users.Add(user);
        context.UserSettings.Add(
            new UserSettings { UserID = user.Id, RecurringReminderLeadTimeDays = leadTimeDays }
        );
        await context.SaveChangesAsync();

        var ranges = new List<(DateOnly Start, DateOnly End)>();
        var recurringRuleService = new Mock<IRecurringRuleService>();
        recurringRuleService
            .Setup(service =>
                service.ReadExpectedPaymentsAsync(
                    user.Id,
                    It.IsAny<DateOnly>(),
                    It.IsAny<DateOnly>()
                )
            )
            .Callback<Guid, DateOnly, DateOnly>((_, start, end) => ranges.Add((start, end)))
            .ReturnsAsync(
                (IReadOnlyList<RecurringForecastOccurrenceResponse>)
                    [new() { Date = today, MerchantName = "Electric bill" }]
            );
        var dispatcher = new Mock<INotificationDispatcher>();
        dispatcher
            .Setup(service =>
                service.HasEnabledDeliveryAsync(user.Id, NotificationEventTypes.RecurringReminder)
            )
            .ReturnsAsync(true);
        var nowProvider = new Mock<INowProvider>();
        nowProvider.Setup(provider => provider.Today).Returns(today);

        await CreateService(
                context,
                recurringRuleService.Object,
                dispatcher.Object,
                nowProvider.Object
            )
            .CheckAfterSyncAsync(user.Id);

        dispatcher.Verify(
            item => item.DispatchAsync(It.IsAny<NotificationEvent>()),
            Times.Exactly(expectedStart is null ? 0 : 1)
        );
        if (expectedStart is null)
        {
            ranges.Should().BeEmpty();
            return;
        }

        ranges.Should().Equal((ToDate(expectedStart)!.Value, ToDate(expectedEnd)!.Value));
        (
            await context
                .ApplicationUsers.Where(applicationUser => applicationUser.Id == user.Id)
                .Select(applicationUser => applicationUser.RecurringRemindersCoveredThrough)
                .SingleAsync()
        )
            .Should()
            .Be(today.AddDays(leadTimeDays));

        DateOnly? ToDate(int? days) => days is null ? null : today.AddDays(days.Value);
    }

    private static RecurringReminderNotificationService CreateService(
        UserDataContext context,
        IRecurringRuleService recurringRuleService,
        INotificationDispatcher dispatcher,
        INowProvider nowProvider
    ) =>
        new(
            context,
            recurringRuleService,
            dispatcher,
            nowProvider,
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            Mock.Of<ILogger<RecurringReminderNotificationService>>()
        );
}
