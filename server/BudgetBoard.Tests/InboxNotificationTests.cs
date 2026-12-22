using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.IntegrationTests.Fakers;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BudgetBoard.IntegrationTests;

public sealed class InboxNotificationTests
{
    [Fact]
    public async Task RetentionService_PrunesOldAndExcessNotificationsPerUser()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>().UseSqlite(connection).Options
        );
        await context.Database.EnsureCreatedAsync();

        var user = new ApplicationUserFaker().Generate();
        var otherUser = new ApplicationUserFaker().Generate();
        var now = DateTimeOffset.UtcNow;
        context.Users.AddRange(user, otherUser);
        context.InboxNotifications.AddRange(
            Enumerable.Range(0, InboxNotificationRetentionService.MaxNotificationsPerUser + 1)
                .Select(index => new InboxNotification
                {
                    UserID = user.Id,
                    Type = NotificationEventTypes.SyncFailed,
                    Message = index.ToString(),
                    CreatedAt = now.AddMinutes(index),
                })
                .Append(
                    new InboxNotification
                    {
                        UserID = user.Id,
                        Type = NotificationEventTypes.SyncFailed,
                        Message = "expired",
                        CreatedAt = now.AddDays(
                            -InboxNotificationRetentionService.RetentionDays - 1
                        ),
                    }
                )
                .Concat(
                    Enumerable.Range(
                        1,
                        InboxNotificationRetentionService.MaxNotificationsPerUser - 1
                    )
                        .Select(index => new InboxNotification
                        {
                            UserID = otherUser.Id,
                            Type = NotificationEventTypes.SyncFailed,
                            Message = $"newer-{index}",
                            CreatedAt = now.AddMinutes(index),
                        })
                )
                .Append(
                    new InboxNotification
                    {
                        UserID = otherUser.Id,
                        Type = NotificationEventTypes.SyncFailed,
                        Message = "tied-a",
                        CreatedAt = now,
                    }
                )
                .Append(
                    new InboxNotification
                    {
                        UserID = otherUser.Id,
                        Type = NotificationEventTypes.SyncFailed,
                        Message = "tied-b",
                        CreatedAt = now,
                    }
                )
        );
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var retention = new InboxNotificationRetentionService(context);
        await retention.PruneAsync(CancellationToken.None);

        var saved = await context.InboxNotifications
            .AsNoTracking()
            .Where(item => item.UserID == user.Id)
            .ToListAsync();
        saved.Count.Should().Be(InboxNotificationRetentionService.MaxNotificationsPerUser);
        saved.Should().NotContain(item => item.Message == "expired");
        saved.Should().NotContain(item => item.Message == "0");

        var otherUserSaved = await context.InboxNotifications
            .AsNoTracking()
            .Where(item => item.UserID == otherUser.Id)
            .ToListAsync();
        otherUserSaved.Count.Should().Be(InboxNotificationRetentionService.MaxNotificationsPerUser);
        otherUserSaved.Count(item => item.Message is "tied-a" or "tied-b").Should().Be(1);
    }

    [Fact]
    public async Task Broadcaster_SignalsEverySessionForOnlyTheMatchingUser()
    {
        var broadcaster = new InboxNotificationBroadcaster();
        var userId = Guid.NewGuid();
        using var first = broadcaster.Subscribe(userId)!;
        using var second = broadcaster.Subscribe(userId)!;
        using var other = broadcaster.Subscribe(Guid.NewGuid())!;

        broadcaster.Publish(userId);

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await first.WaitAsync(deadline.Token);
        await second.WaitAsync(deadline.Token);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            other.WaitAsync(timeout.Token)
        );
    }

    [Fact]
    public async Task Broadcaster_WaitAsyncReturnsFalseForTimeoutOrCancellation()
    {
        var broadcaster = new InboxNotificationBroadcaster();
        var userId = Guid.NewGuid();
        using var subscription = broadcaster.Subscribe(userId)!;

        (await subscription.WaitAsync(TimeSpan.FromMilliseconds(10), CancellationToken.None))
            .Should()
            .BeFalse();

        broadcaster.Publish(userId);
        (await subscription.WaitAsync(TimeSpan.FromSeconds(1), CancellationToken.None))
            .Should()
            .BeTrue();

        using var cancellation = new CancellationTokenSource();
        var wait = subscription.WaitAsync(TimeSpan.FromSeconds(1), cancellation.Token);
        cancellation.Cancel();
        (await wait).Should().BeFalse();
    }

    [Fact]
    public async Task Writer_SavesOnceWithoutProvider_AndHonorsIndependentPreferences()
    {
        var services = new ServiceCollection();
        services.AddDbContext<UserDataContext>(options =>
            options.UseInMemoryDatabase(
                nameof(Writer_SavesOnceWithoutProvider_AndHonorsIndependentPreferences)
            )
        );
        await using var provider = services.BuildServiceProvider();
        var user = new ApplicationUserFaker().Generate();
        await using (var scope = provider.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
            context.Users.Add(user);
            context.DisabledInboxEvents.Add(
                new DisabledInboxEvent
                {
                    UserID = user.Id,
                    EventType = NotificationEventTypes.ImportFailed,
                }
            );
            await context.SaveChangesAsync();
        }

        var broadcaster = new InboxNotificationBroadcaster();
        using var subscription = broadcaster.Subscribe(user.Id)!;
        var writer = new InboxNotificationWriter(
            provider.GetRequiredService<IServiceScopeFactory>(),
            broadcaster
        );
        var transactionSummary = CreateTransactionSummary();
        await writer.WriteAsync(
            new NotificationEvent(
                user.Id,
                NotificationEventTypes.SyncFailed,
                "message",
                "details",
                transactionSummary,
                "https://github.com/teelur/budget-board/releases/tag/v3.0.0"
            )
        );
        await writer.WriteAsync(
            new NotificationEvent(user.Id, NotificationEventTypes.ImportFailed, "disabled")
        );
        await writer.WriteAsync(new NotificationEvent(user.Id, "test", "provider test"));

        await subscription.WaitAsync(new CancellationTokenSource(TimeSpan.FromSeconds(1)).Token);
        await using var verification = provider.CreateAsyncScope();
        var saved = await verification
            .ServiceProvider.GetRequiredService<UserDataContext>()
            .InboxNotifications.SingleAsync();
        saved.UserID.Should().Be(user.Id);
        saved.Type.Should().Be(NotificationEventTypes.SyncFailed);
        saved.Message.Should().Be("message");
        saved.Details.Should().Be("details");
        saved.TransactionSummary.Should().NotBeNull();
        saved.Link.Should().Be("https://github.com/teelur/budget-board/releases/tag/v3.0.0");
        saved.ReadAt.Should().BeNull();

        var verificationContext =
            verification.ServiceProvider.GetRequiredService<UserDataContext>();
        var preferences = new InboxNotificationService(verificationContext, broadcaster);
        var page = await preferences.ReadAsync(user.Id, null, null, CancellationToken.None);
        page.Items.Should().ContainSingle();
        page.Items[0].TransactionSummary.Should().BeEquivalentTo(transactionSummary);
        page.Items[0].Link.Should().Be(saved.Link);
        await preferences.SetPreferencesAsync(
            user.Id,
            [NotificationEventTypes.ImportFailed],
            CancellationToken.None
        );
        await writer.WriteAsync(
            new NotificationEvent(user.Id, NotificationEventTypes.SyncFailed, "now disabled")
        );
        await writer.WriteAsync(
            new NotificationEvent(user.Id, NotificationEventTypes.ImportFailed, "now enabled")
        );

        (await preferences.ReadPreferencesAsync(user.Id, CancellationToken.None))
            .EnabledEventTypes.Should()
            .BeEquivalentTo([NotificationEventTypes.ImportFailed]);
        var messages = await verificationContext
            .InboxNotifications.AsNoTracking()
            .Select(item => item.Message)
            .ToArrayAsync();
        messages.Should().BeEquivalentTo(["message", "now enabled"]);
    }

    private static NotificationTransactionSummary CreateTransactionSummary() =>
        new(
            "USD",
            2,
            [
                new NotificationTransactionItem(
                    new DateOnly(2026, 12, 22),
                    "Market",
                    "Food: Groceries",
                    -42.5m,
                    "12/22/2026",
                    "-$42.50"
                ),
            ],
            0
        );

    [Fact]
    public async Task Service_ReadAndDeleteActions_AreScopedToOwner()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>().UseSqlite(connection).Options
        );
        await context.Database.EnsureCreatedAsync();
        var owner = new ApplicationUserFaker().Generate();
        var other = new ApplicationUserFaker().Generate();
        var first = new InboxNotification
        {
            UserID = owner.Id,
            Type = "sync_failed",
            Message = "first",
        };
        var second = new InboxNotification
        {
            UserID = owner.Id,
            Type = "sync_failed",
            Message = "second",
        };
        var otherItem = new InboxNotification
        {
            UserID = other.Id,
            Type = "sync_failed",
            Message = "other",
        };
        context.Users.AddRange(owner, other);
        context.InboxNotifications.AddRange(first, second, otherItem);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var broadcaster = new InboxNotificationBroadcaster();
        using var ownerSubscription = broadcaster.Subscribe(owner.Id)!;
        using var otherSubscription = broadcaster.Subscribe(other.Id)!;
        var service = new InboxNotificationService(context, broadcaster);

        await service.MarkReadAsync(owner.Id, [first.ID, otherItem.ID], CancellationToken.None);
        (await service.CountUnreadAsync(owner.Id, CancellationToken.None)).Should().Be(1);
        (await service.CountUnreadAsync(other.Id, CancellationToken.None)).Should().Be(1);
        await ownerSubscription.WaitAsync(
            new CancellationTokenSource(TimeSpan.FromSeconds(1)).Token
        );
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            otherSubscription.WaitAsync(timeout.Token)
        );
        (await service.DeleteAsync(owner.Id, otherItem.ID, CancellationToken.None))
            .Should()
            .BeFalse();
        await service.MarkReadAsync(owner.Id, null, CancellationToken.None);
        (await service.CountUnreadAsync(owner.Id, CancellationToken.None)).Should().Be(0);
        await service.DeleteAllAsync(owner.Id, CancellationToken.None);
        (await context.InboxNotifications.AsNoTracking().CountAsync()).Should().Be(1);
        (await service.CountUnreadAsync(other.Id, CancellationToken.None)).Should().Be(1);
    }

    [Fact]
    public async Task Read_MalformedTransactionSummaryDoesNotBreakThePage()
    {
        var services = new ServiceCollection();
        services.AddDbContext<UserDataContext>(options =>
            options.UseInMemoryDatabase(nameof(Read_MalformedTransactionSummaryDoesNotBreakThePage))
        );
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        context.InboxNotifications.Add(
            new InboxNotification
            {
                UserID = user.Id,
                Type = NotificationEventTypes.TransactionsAdded,
                Message = "Transactions added",
                TransactionSummary = "{not valid json",
            }
        );
        await context.SaveChangesAsync();

        var service = new InboxNotificationService(
            context,
            new InboxNotificationBroadcaster()
        );
        var page = await service.ReadAsync(
            user.Id,
            null,
            null,
            CancellationToken.None
        );

        page.Items.Should().ContainSingle();
        page.Items[0].TransactionSummary.Should().BeNull();
    }

    [Fact]
    public async Task Preferences_DefaultToAll_AndOnlyChangeTheSpecifiedUser()
    {
        var helper = new TestHelper();
        var service = new InboxNotificationService(
            helper.UserDataContext,
            new InboxNotificationBroadcaster()
        );
        var userId = helper.demoUser.Id;
        (await service.ReadPreferencesAsync(userId, CancellationToken.None))
            .EnabledEventTypes.Should()
            .BeEquivalentTo(NotificationEventTypes.All);
        await service.SetPreferencesAsync(
            userId,
            [NotificationEventTypes.SyncFailed],
            CancellationToken.None
        );
        (await service.ReadPreferencesAsync(userId, CancellationToken.None))
            .EnabledEventTypes.Should()
            .BeEquivalentTo([NotificationEventTypes.SyncFailed]);
        (await service.ReadPreferencesAsync(Guid.NewGuid(), CancellationToken.None))
            .EnabledEventTypes.Should()
            .BeEquivalentTo(NotificationEventTypes.All);
        await service.SetPreferencesAsync(
            userId,
            NotificationEventTypes.All.ToArray(),
            CancellationToken.None
        );
        (await service.ReadPreferencesAsync(userId, CancellationToken.None))
            .EnabledEventTypes.Should()
            .BeEquivalentTo(NotificationEventTypes.All);
    }

    [Fact]
    public void Pagination_TranslatesStableCursorToPostgresSql()
    {
        using var context = new UserDataContext(
            new DbContextOptionsBuilder<UserDataContext>()
                .UseNpgsql("Host=localhost;Database=budgetboard;Username=budgetboard")
                .Options
        );
        var userId = Guid.NewGuid();
        var time = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        var sql = context
            .InboxNotifications.Where(item =>
                item.UserID == userId
                && (item.CreatedAt < time || (item.CreatedAt == time && item.ID.CompareTo(id) < 0))
            )
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.ID)
            .Take(InboxNotificationService.PageSize + 1)
            .ToQueryString();
        sql.Should().Contain("ORDER BY");
        sql.Should().Contain("UserID");
        sql.Should().Contain("CreatedAt");
        sql.Should().Contain("ID");
    }

    [Fact]
    public async Task Pagination_ExecutesWithTiedCreatedAtValues()
    {
        var services = new ServiceCollection();
        services.AddDbContext<UserDataContext>(options =>
            options.UseInMemoryDatabase(nameof(Pagination_ExecutesWithTiedCreatedAtValues))
        );
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
        var user = new ApplicationUserFaker().Generate();
        context.Users.Add(user);
        var createdAt = DateTimeOffset.UtcNow;
        context.InboxNotifications.AddRange(
            Enumerable.Range(0, InboxNotificationService.PageSize + 1)
                .Select(index => new InboxNotification
                {
                    UserID = user.Id,
                    Type = NotificationEventTypes.SyncFailed,
                    Message = index.ToString(),
                    CreatedAt = createdAt,
                })
        );
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var service = new InboxNotificationService(
            context,
            new InboxNotificationBroadcaster()
        );
        var first = await service.ReadAsync(
            user.Id,
            null,
            null,
            CancellationToken.None
        );
        var last = first.Items[^1];
        var second = await service.ReadAsync(
            user.Id,
            last.CreatedAt,
            last.Id,
            CancellationToken.None
        );

        first.Items.Should().HaveCount(InboxNotificationService.PageSize);
        first.HasMore.Should().BeTrue();
        second.Items.Should().ContainSingle();
    }

}
