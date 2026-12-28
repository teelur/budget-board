using BudgetBoard.Database.Data;
using BudgetBoard.Service.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;

namespace BudgetBoard.IntegrationTests;

public class DatabaseMigrationRunnerTests
{
    [Fact]
    public async Task RunAsync_WhenPasswordAuthenticationFails_ReturnsFalseWithoutRetrying()
    {
        var logger = new TestLogger<DatabaseMigrationRunner>();
        var runner = new DatabaseMigrationRunner(logger, CreateKeyLocalizer());
        var attempts = 0;
        var lookups = 0;

        var result = await runner.RunAsync(
            _ =>
            {
                attempts++;
                return Task.FromException(
                    new PostgresException(
                        "password authentication failed",
                        "FATAL",
                        "FATAL",
                        "28P01"
                    )
                );
            },
            _ =>
            {
                lookups++;
                return Task.FromResult<IReadOnlyList<DatabaseLockHolder>>([]);
            }
        );

        result.Should().BeFalse();
        attempts.Should().Be(1);
        lookups.Should().Be(0);
        logger
            .Messages.Should()
            .ContainSingle(message => message.Contains("DatabaseMigrationInvalidCredentialsLog"));
        logger.Messages.Should().NotContain(message => message.Contains("secret-password"));
    }

    [Fact]
    public async Task RunAsync_WhenLockLookupFails_StillReportsMigrationFailure()
    {
        var logger = new TestLogger<DatabaseMigrationRunner>();
        var runner = new DatabaseMigrationRunner(logger, CreateKeyLocalizer());

        var result = await runner.RunAsync(
            _ =>
                Task.FromException(
                    new NpgsqlException("Exception while reading", new TimeoutException())
                ),
            _ =>
                Task.FromException<IReadOnlyList<DatabaseLockHolder>>(
                    new InvalidOperationException("lookup failed")
                )
        );

        result.Should().BeFalse();
        logger
            .Messages.Should()
            .Equal("DatabaseMigrationFailedLog", "DatabaseMigrationLockLookupFailedLog");
    }

    [SuperuserServiceTests.PostgreSqlFact]
    public async Task RunAsync_WhenAnotherSessionBlocksMigration_LogsThatSession()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            "BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING"
        )!;
        var databaseName = $"migration_lock_{Guid.NewGuid():N}";
        await using var adminConnection = new NpgsqlConnection(connectionString);
        await adminConnection.OpenAsync();
        await ExecuteAsync(adminConnection, $"CREATE DATABASE {databaseName}");

        try
        {
            var testConnectionString = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Database = databaseName,
                Pooling = false,
            };
            await using var context = new UserDataContext(
                new DbContextOptionsBuilder<UserDataContext>()
                    .UseNpgsql(testConnectionString.ConnectionString)
                    .Options
            );
            await context.Database.MigrateAsync();

            testConnectionString.ApplicationName = "stuck-backup";
            await using var blocker = new NpgsqlConnection(testConnectionString.ConnectionString);
            await blocker.OpenAsync();
            await using var transaction = await blocker.BeginTransactionAsync();
            await ExecuteAsync(
                blocker,
                "LOCK TABLE \"__EFMigrationsHistory\" IN ACCESS SHARE MODE"
            );

            var logger = new TestLogger<DatabaseMigrationRunner>();
            var localizer = new StringLocalizer<LogStrings>(
                new ResourceManagerStringLocalizerFactory(
                    Options.Create(new LocalizationOptions()),
                    NullLoggerFactory.Instance
                )
            );
            context.Database.SetCommandTimeout(1);

            var result = await new DatabaseMigrationRunner(logger, localizer).RunAsync(context);

            result.Should().BeFalse();
            logger
                .Messages.Should()
                .ContainSingle(message =>
                    message.Contains($"PID: {blocker.ProcessID};")
                    && message.Contains("application: stuck-backup;")
                    && message.Contains("state: idle in transaction;")
                );
            logger.Messages.Should().HaveCount(2);
        }
        finally
        {
            await ExecuteAsync(adminConnection, $"DROP DATABASE {databaseName} WITH (FORCE)");
        }
    }

    private static IStringLocalizer<LogStrings> CreateKeyLocalizer()
    {
        var logLocalizer = new Mock<IStringLocalizer<LogStrings>>();
        logLocalizer
            .Setup(localizer => localizer[It.IsAny<string>()])
            .Returns((string key) => new LocalizedString(key, key));
        return logLocalizer.Object;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string commandText)
    {
        await using var command = new NpgsqlCommand(commandText, connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class TestLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
