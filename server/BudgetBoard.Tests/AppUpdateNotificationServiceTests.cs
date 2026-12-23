using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class AppUpdateNotificationServiceTests
{
    [Fact]
    public async Task Check_DispatchesOncePerUserAndVersion_EvenWhenRepeated()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>().UseSqlite(connection).Options
        );
        await context.Database.EnsureCreatedAsync();
        var users = new ApplicationUserFaker().Generate(2);
        context.Users.AddRange(users);
        await context.SaveChangesAsync();

        var updates = new Mock<IAppUpdateService>();
        var version = "v3.1.0";
        updates
            .Setup(service => service.GetLatestAsync("stable", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
                new AppUpdateResponse(
                    "stable",
                    version,
                    $"https://github.com/teelur/budget-board/releases/tag/{version}"
                )
            );
        var dispatcher = EnabledDispatcher();
        var service = CreateService(context, updates.Object, dispatcher.Object);

        await service.CheckAsync(users[0].Id, CancellationToken.None);
        await service.CheckAsync(users[0].Id, CancellationToken.None);
        await service.CheckAsync(users[1].Id, CancellationToken.None);
        version = "v3.2.0";
        await service.CheckAsync(users[0].Id, CancellationToken.None);

        dispatcher.Verify(
            d =>
                d.TryDispatchAsync(
                    It.Is<NotificationEvent>(n =>
                        n.UserId == users[0].Id
                        && n.Type == NotificationEventTypes.AppUpdateAvailable
                        && n.Link == "https://github.com/teelur/budget-board/releases/tag/v3.1.0"
                    )
                ),
            Times.Once
        );
        dispatcher.Verify(d => d.TryDispatchAsync(It.IsAny<NotificationEvent>()), Times.Exactly(3));
        (await context.AppUpdateNotificationStates.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task Check_RetriesWhenDeliveryFails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>().UseSqlite(connection).Options
        );
        await context.Database.EnsureCreatedAsync();
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var updates = new Mock<IAppUpdateService>();
        updates
            .Setup(service => service.GetLatestAsync("stable", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new AppUpdateResponse(
                    "stable",
                    "v3.1.0",
                    "https://github.com/teelur/budget-board/releases/tag/v3.1.0"
                )
            );
        var attempts = 0;
        var dispatcher = EnabledDispatcher();
        dispatcher
            .Setup(d => d.TryDispatchAsync(It.IsAny<NotificationEvent>()))
            .ReturnsAsync(() => ++attempts > 1);
        var service = CreateService(context, updates.Object, dispatcher.Object);

        await service.CheckAsync(user.Id, CancellationToken.None);
        (await context.AppUpdateNotificationStates.CountAsync()).Should().Be(0);

        await service.CheckAsync(user.Id, CancellationToken.None);

        attempts.Should().Be(2);
        (await context.AppUpdateNotificationStates.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Check_RespectsPreferencesAndGlobalSwitch_AndRejectsUntrustedOrOldUpdates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>().UseSqlite(connection).Options
        );
        await context.Database.EnsureCreatedAsync();
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var updates = new Mock<IAppUpdateService>();
        var update = new AppUpdateResponse(
            "stable",
            "v3.0.0",
            "https://github.com/teelur/budget-board/releases/tag/v3.0.0"
        );
        updates
            .Setup(service => service.GetLatestAsync("stable", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => update);
        var disabled = new Mock<INotificationDispatcher>();
        var service = CreateService(context, updates.Object, disabled.Object);
        await service.CheckAsync(user.Id, CancellationToken.None);
        updates.Verify(
            service => service.GetLatestAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never
        );

        var dispatcher = EnabledDispatcher();
        var globalDisabled = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["DISABLE_UPDATE_CHECK"] = "true" }
            )
            .Build();
        await CreateService(context, updates.Object, dispatcher.Object, globalDisabled)
            .CheckAsync(user.Id, CancellationToken.None);
        updates.Verify(
            service => service.GetLatestAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never
        );

        await CreateService(
                context,
                updates.Object,
                dispatcher.Object,
                new ConfigurationBuilder().Build()
            )
            .CheckAsync(user.Id, CancellationToken.None);
        updates.Verify(
            service => service.GetLatestAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never
        );

        service = CreateService(context, updates.Object, dispatcher.Object);
        await service.CheckAsync(user.Id, CancellationToken.None);
        update = update with { LatestVersion = "v2.9.0" };
        await service.CheckAsync(user.Id, CancellationToken.None);
        update = update with { LatestVersion = "v3.1.0", Url = "https://example.com/release" };
        await service.CheckAsync(user.Id, CancellationToken.None);
        await CreateService(
                context,
                updates.Object,
                dispatcher.Object,
                currentVersion: "invalid"
            )
            .CheckAsync(user.Id, CancellationToken.None);

        dispatcher.Verify(d => d.TryDispatchAsync(It.IsAny<NotificationEvent>()), Times.Never);
        (await context.AppUpdateNotificationStates.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Check_DevBuild_OnlyNotifiesForDifferentCommit()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>().UseSqlite(connection).Options
        );
        await context.Database.EnsureCreatedAsync();
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var updates = new Mock<IAppUpdateService>();
        updates
            .Setup(service => service.GetLatestAsync("dev", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new AppUpdateResponse(
                    "dev",
                    "sha-abcdef1",
                    "https://github.com/teelur/budget-board/actions/runs/123"
                )
            );
        var dispatcher = EnabledDispatcher();
        var service = CreateService(
            context,
            updates.Object,
            dispatcher.Object,
            currentVersion: "sha-abcdef1"
        );

        await service.CheckAsync(user.Id, CancellationToken.None);
        await CreateService(
                context,
                updates.Object,
                dispatcher.Object,
                currentVersion: "sha-1234567"
            )
            .CheckAsync(user.Id, CancellationToken.None);
        dispatcher.Verify(d => d.TryDispatchAsync(It.IsAny<NotificationEvent>()), Times.Once);
    }

    [Fact]
    public async Task Check_DeliversAccordingToIndependentInboxAndExternalPreferences()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddDbContext<UserDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
        await context.Database.EnsureCreatedAsync();
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        context.DisabledInboxEvents.Add(
            new DisabledInboxEvent
            {
                UserID = user.Id,
                EventType = NotificationEventTypes.AppUpdateAvailable,
            }
        );
        var destination = new NotificationDestination
        {
            UserID = user.Id,
            Name = "updates",
            Provider = "test",
            Configuration = "{}",
            EventTypes = "[\"app_update_available\"]",
        };
        context.NotificationDestinations.Add(destination);
        await context.SaveChangesAsync();

        var broadcaster = new InboxNotificationBroadcaster();
        var writer = new InboxNotificationWriter(
            provider.GetRequiredService<IServiceScopeFactory>(),
            broadcaster
        );
        var external = new Mock<INotificationDestinationProvider>();
        external.SetupGet(p => p.Provider).Returns("test");
        external
            .Setup(p =>
                p.SendAsync(
                    It.IsAny<NotificationDestination>(),
                    It.IsAny<NotificationEvent>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);
        var dispatcher = new NotificationDispatcher(
            context,
            [external.Object],
            writer,
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>(),
            Mock.Of<ILogger<NotificationDispatcher>>()
        );
        var version = "v3.1.0";
        var updates = new Mock<IAppUpdateService>();
        updates
            .Setup(s => s.GetLatestAsync("stable", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
                new AppUpdateResponse(
                    "stable",
                    version,
                    $"https://github.com/teelur/budget-board/releases/tag/{version}"
                )
            );
        var service = CreateService(context, updates.Object, dispatcher);
        await service.CheckAsync(user.Id, CancellationToken.None);
        (await context.InboxNotifications.CountAsync()).Should().Be(0);
        external.Verify(
            p =>
                p.SendAsync(
                    It.IsAny<NotificationDestination>(),
                    It.Is<NotificationEvent>(n => n.Link != null && n.Message.Contains(n.Link)),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );

        context.DisabledInboxEvents.RemoveRange(context.DisabledInboxEvents);
        destination.Enabled = false;
        await context.SaveChangesAsync();
        version = "v3.2.0";
        await service.CheckAsync(user.Id, CancellationToken.None);
        var inboxItem = await context.InboxNotifications.SingleAsync();
        inboxItem.Link.Should().Be("https://github.com/teelur/budget-board/releases/tag/v3.2.0");
        external.Verify(
            p =>
                p.SendAsync(
                    It.IsAny<NotificationDestination>(),
                    It.IsAny<NotificationEvent>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    private static Mock<INotificationDispatcher> EnabledDispatcher()
    {
        var dispatcher = new Mock<INotificationDispatcher>();
        dispatcher
            .Setup(d =>
                d.HasEnabledDeliveryAsync(
                    It.IsAny<Guid>(),
                    NotificationEventTypes.AppUpdateAvailable
                )
            )
            .ReturnsAsync(true);
        dispatcher
            .Setup(d => d.TryDispatchAsync(It.IsAny<NotificationEvent>()))
            .ReturnsAsync(true);
        return dispatcher;
    }

    private static AppUpdateNotificationService CreateService(
        UserDataContext context,
        IAppUpdateService updates,
        INotificationDispatcher dispatcher,
        IConfiguration? configuration = null,
        string currentVersion = "v3.0.0"
    )
    {
        var localizer = new Mock<IStringLocalizer<ApiResponseStrings>>();
        localizer
            .Setup(l => l["NotificationAppUpdateAvailable", It.IsAny<object[]>()])
            .Returns(
                (string name, object[] args) =>
                    new LocalizedString(name, $"Update {args[0]}. {args[1]}")
            );
        return new AppUpdateNotificationService(
            context,
            updates,
            dispatcher,
            configuration
                ?? new ConfigurationBuilder()
                    .AddInMemoryCollection(
                        new Dictionary<string, string?> { ["APP_VERSION"] = currentVersion }
                    )
                    .Build(),
            localizer.Object
        );
    }
}
