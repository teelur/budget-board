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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using Npgsql;
using PostgreSqlFact = BudgetBoard.IntegrationTests.SuperuserServiceTests.PostgreSqlFactAttribute;

namespace BudgetBoard.IntegrationTests;

/// <summary>
/// Paths of the transaction service that only run against a real database.
/// </summary>
[Collection("IntegrationTests")]
public class TransactionServiceRelationalTests
{
    [Fact]
    public async Task LinkAndUnlinkTransactionsAsync_WithRelationalProvider_RemovesTheLink()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = CreateContext(o => o.UseSqlite(connection));
        var (userId, source, target) = await SeedPairAsync(context);
        var service = CreateService(context);

        await service.LinkTransactionsAsync(userId, LinkRequest(source, target));
        var unlinked = await service.UnlinkTransactionAsync(userId, source.ID);

        unlinked.Should().HaveCount(2);
        (await context.TransactionLinks.AsNoTracking().AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task LinkTransactionsAsync_WhenTheSaveLosesARace_ReportsAlreadyLinked()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var failure = new FailingSaveInterceptor();
        await using var context = CreateContext(o =>
            o.UseSqlite(connection).AddInterceptors(failure)
        );
        var (userId, source, target) = await SeedPairAsync(context);
        var service = CreateService(context);
        failure.Enabled = true;

        var link = () => service.LinkTransactionsAsync(userId, LinkRequest(source, target));

        await link.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("TransactionAlreadyLinkedError");
    }

    [Fact]
    public async Task TransactionChanges_LoadOnlyTheTransactionsTheyWorkOn()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = CreateContext(o => o.UseSqlite(connection));
        var (userId, source, target) = await SeedPairAsync(context);
        var service = CreateService(context);
        await service.LinkTransactionsAsync(userId, LinkRequest(source, target));
        var unrelated = new TransactionFaker([source.AccountID]).Generate();
        context.Transactions.Add(unrelated);
        await context.SaveChangesAsync();

        // Start each operation from nothing, as a new request would.
        async Task ActAsync(Func<Task> act)
        {
            context.ChangeTracker.Clear();
            await act();
            context
                .ChangeTracker.Entries<Transaction>()
                .Select(e => e.Entity.ID)
                .Should()
                .BeSubsetOf([source.ID, target.ID]);
        }

        // Deleting one side of a link needs the other side loaded too.
        await ActAsync(() => service.DeleteTransactionsAsync(userId, [source.ID]));
        await ActAsync(() => service.RestoreTransactionsAsync(userId, [source.ID]));
        await ActAsync(() => service.LinkTransactionsAsync(userId, LinkRequest(source, target)));
        await ActAsync(async () =>
            (await service.UnlinkTransactionAsync(userId, source.ID)).Should().HaveCount(2)
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteAndRestoreTransactionsAsync_WhenTwoRequestsRace_MoveTheBalanceOnce(
        bool restoring
    )
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var first = CreateContext(o => o.UseSqlite(connection));
        var (userId, source, _) = await SeedPairAsync(first);
        var account = await first.Accounts.SingleAsync(a => a.ID == source.AccountID);
        account.Source = AccountSource.Manual;
        first.Balances.Add(
            new Balance
            {
                AccountID = account.ID,
                Date = source.Date,
                Amount = 100,
            }
        );
        await first.SaveChangesAsync();
        Guid[] ids = [source.ID];
        if (restoring)
        {
            await CreateService(first).DeleteTransactionsAsync(userId, ids);
        }

        // The second request reads everything before the first one saves.
        await using var second = CreateContext(o => o.UseSqlite(connection));
        await second.Accounts.Include(a => a.Transactions).Include(a => a.Balances).LoadAsync();
        Task ChangeAsync(UserDataContext context) =>
            restoring
                ? CreateService(context).RestoreTransactionsAsync(userId, ids)
                : CreateService(context).DeleteTransactionsAsync(userId, ids);

        await ChangeAsync(first);
        var balance = await ReadBalanceAsync();
        var late = () => ChangeAsync(second);

        await late.Should()
            .ThrowAsync<BudgetBoardServiceException>()
            .WithMessage("TransactionChangedError");
        (await ReadBalanceAsync()).Should().Be(balance);

        Task<decimal> ReadBalanceAsync() =>
            first
                .Balances.AsNoTracking()
                .Where(b => b.AccountID == account.ID)
                .Select(b => b.Amount)
                .SingleAsync();
    }

    // PostgreSQL stores times less precisely than .NET, which the check on the deleted time must
    // survive.
    [PostgreSqlFact]
    public async Task DeleteAndRestoreTransactionsAsync_OnPostgres_MatchTheSavedDeletedTime()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING")
        )
        {
            Database = $"transaction_tests_{Guid.NewGuid():N}",
        }.ConnectionString;
        await using var context = CreateContext(o => o.UseNpgsql(connectionString));
        try
        {
            var (userId, source, _) = await SeedPairAsync(context);
            var service = CreateService(context, nowProvider: new NowProvider());

            await service.DeleteTransactionsAsync(userId, [source.ID]);
            await service.RestoreTransactionsAsync(userId, [source.ID]);
            await service.DeleteTransactionsAsync(userId, [source.ID]);
            context.ChangeTracker.Clear();
            await service.RestoreTransactionsAsync(userId, [source.ID]);

            (await context.Transactions.AsNoTracking().SingleAsync(t => t.ID == source.ID))
                .Deleted.Should()
                .BeNull();
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    [PostgreSqlFact]
    public async Task CreateTransactionAsync_WhenManyRequestsRaceOnOneAccount_KeepsEveryAmount()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING")
        )
        {
            Database = $"transaction_tests_{Guid.NewGuid():N}",
        }.ConnectionString;
        UserDataContext Connect() =>
            CreateContext(o =>
                o.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
            );
        await using var context = Connect();
        try
        {
            var (userId, source, _) = await SeedPairAsync(context);
            var account = await context.Accounts.SingleAsync(a => a.ID == source.AccountID);
            account.Source = AccountSource.Manual;
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            context.Balances.Add(
                new Balance
                {
                    AccountID = account.ID,
                    Date = today.AddDays(-1),
                    Amount = 100,
                }
            );
            await context.SaveChangesAsync();

            await Task.WhenAll(
                Enumerable
                    .Range(0, 10)
                    .Select(async _ =>
                    {
                        await using var request = Connect();
                        await CreateService(request)
                            .CreateTransactionAsync(
                                userId,
                                new TransactionCreateRequest
                                {
                                    AccountID = account.ID,
                                    Amount = 1,
                                    Date = today,
                                }
                            );
                    })
            );

            var balances = await context
                .Balances.AsNoTracking()
                .Where(b => b.AccountID == account.ID && b.Date == today)
                .ToListAsync();
            balances.Should().ContainSingle().Which.Amount.Should().Be(110);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task CreateTransactionAsync_WithDataLoadedEarlier_AddsToTheLatestBalances()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = CreateContext(o => o.UseSqlite(connection));
        var (userId, source, _) = await SeedPairAsync(context);
        var account = await context.Accounts.SingleAsync(a => a.ID == source.AccountID);
        account.Source = AccountSource.Manual;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        context.Balances.Add(
            new Balance
            {
                AccountID = account.ID,
                Date = today.AddDays(-1),
                Amount = 100,
            }
        );
        await context.SaveChangesAsync();
        var loadedEarlier = await context
            .ApplicationUsers.Include(u => u.Accounts)
            .ThenInclude(a => a.Balances)
            .SingleAsync(u => u.Id == userId);

        // Another request changes the balances in the meantime.
        await using (var other = CreateContext(o => o.UseSqlite(connection)))
        {
            (await other.Balances.SingleAsync()).Amount = 200;
            other.Balances.Add(
                new Balance
                {
                    AccountID = account.ID,
                    Date = today,
                    Amount = 250,
                }
            );
            await other.SaveChangesAsync();
        }

        await CreateService(context)
            .CreateTransactionAsync(
                loadedEarlier,
                new TransactionCreateRequest
                {
                    AccountID = account.ID,
                    Amount = 1,
                    Date = today,
                }
            );

        (
            await context
                .Balances.AsNoTracking()
                .OrderBy(b => b.Date)
                .Select(b => b.Amount)
                .ToListAsync()
        )
            .Should()
            .Equal(200, 251);
    }

    [PostgreSqlFact]
    public async Task CreateTransactionAsync_OnPostgres_ComparesBudgetsWhileHoldingTheLock()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING")
        )
        {
            Database = $"transaction_tests_{Guid.NewGuid():N}",
        }.ConnectionString;
        await using var context = CreateContext(o => o.UseNpgsql(connectionString));
        try
        {
            var (userId, source, _) = await SeedPairAsync(context);
            var steps = new List<string>();
            void Record(string step) =>
                steps.Add(
                    $"{step} {(context.Database.CurrentTransaction is null ? "outside" : "inside")}"
                );
            var scope = new Mock<INotificationActivityScope>();
            scope.Setup(s => s.CaptureOutcomeAsync()).Callback(() => Record("capture"));
            scope.Setup(s => s.DisposeAsync()).Callback(() => Record("send"));
            var notifications = new Mock<INotificationActivityService>();
            notifications
                .Setup(n => n.BeginAsync(userId))
                .Callback(() => Record("begin"))
                .ReturnsAsync(scope.Object);

            await CreateService(context, notifications: notifications.Object)
                .CreateTransactionAsync(
                    userId,
                    new TransactionCreateRequest
                    {
                        AccountID = source.AccountID,
                        Amount = 1,
                        Date = source.Date,
                    }
                );

            steps.Should().Equal("begin inside", "capture inside", "send outside");
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    [PostgreSqlFact]
    public async Task AutoCategorizeTransactionsAsync_OnPostgres_SavesInsideATransaction()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING")
        )
        {
            Database = $"transaction_tests_{Guid.NewGuid():N}",
        }.ConnectionString;
        await using var context = CreateContext(o =>
            o.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
        );
        try
        {
            var (userId, source, _) = await SeedPairAsync(context);
            var categorizer = new Mock<IAutomaticTransactionCategorizerService>();
            categorizer
                .Setup(c => c.PredictUncategorizedTransactionsAsync(userId))
                .ReturnsAsync(
                    new AutoCategorizerPredictions(
                        [
                            new TransactionUpdateRequest
                            {
                                ID = source.ID,
                                Category = new OptionalField<string?>("Paycheck"),
                            },
                        ],
                        1
                    )
                );
            var service = CreateService(context, categorizer.Object);

            var summary = await service.AutoCategorizeTransactionsAsync(userId);

            summary.Should().Be("AutoCategorizerRunSummary [1, 1]");
            (await context.Transactions.AsNoTracking().SingleAsync(t => t.ID == source.ID))
                .Category.Should()
                .Be("Paycheck");
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    private static UserDataContext CreateContext(
        Action<DbContextOptionsBuilder<UserDataContext>> configure
    )
    {
        var builder = new DbContextOptionsBuilder<UserDataContext>();
        configure(builder);
        var context = new UserDataContext(builder.Options);
        context.Database.EnsureCreated();
        return context;
    }

    private static async Task<(Guid UserId, Transaction Source, Transaction Target)> SeedPairAsync(
        UserDataContext context
    )
    {
        var user = new ApplicationUserFaker().Generate();
        // The faked token can hold text, and the faked time a zone, that PostgreSQL rejects.
        user.SimpleFinAccessToken = string.Empty;
        user.LastSync = DateTime.UtcNow;
        context.Users.Add(user);
        var account = new AccountFaker(user.Id).Generate();
        var institution = new Institution { Name = "Bank", UserID = user.Id };
        context.Institutions.Add(institution);
        account.InstitutionID = institution.ID;
        context.Accounts.Add(account);

        Transaction Create(decimal amount) =>
            new()
            {
                AccountID = account.ID,
                Amount = amount,
                Date = new DateOnly(2026, 1, 1),
                Source = TransactionSource.Manual,
            };
        var source = Create(-10);
        var target = Create(10);
        context.Transactions.AddRange(source, target);
        await context.SaveChangesAsync();
        return (user.Id, source, target);
    }

    private static TransactionLinkRequest LinkRequest(Transaction source, Transaction target) =>
        new() { TransactionID = source.ID, LinkedTransactionID = target.ID };

    private static TransactionService CreateService(
        UserDataContext context,
        IAutomaticTransactionCategorizerService? categorizer = null,
        INowProvider? nowProvider = null,
        INotificationActivityService? notifications = null
    ) =>
        new(
            Mock.Of<ILogger<ITransactionService>>(),
            context,
            nowProvider ?? Mock.Of<INowProvider>(),
            categorizer ?? Mock.Of<IAutomaticTransactionCategorizerService>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>(),
            TestHelper.CreateMockLocalizer<LogStrings>(),
            new TagService(context, TestHelper.CreateMockLocalizer<ResponseStrings>()),
            Mock.Of<IRecurringRuleService>(),
            notifications ?? TestHelper.CreateMockNotificationActivityService()
        );

    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) =>
            Enabled
                ? throw new DbUpdateException("duplicate link")
                : base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}
