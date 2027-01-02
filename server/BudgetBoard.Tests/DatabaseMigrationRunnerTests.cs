using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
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

    [SuperuserServiceTests.PostgreSqlFact]
    public async Task MigrateAsync_AddRecurringMatchDecisions_KeepsExistingRulesAndLinks()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            "BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING"
        )!;
        var databaseName = $"recurring_upgrade_{Guid.NewGuid():N}";
        await using var adminConnection = new NpgsqlConnection(connectionString);
        await adminConnection.OpenAsync();
        await ExecuteAsync(adminConnection, $"CREATE DATABASE {databaseName}");

        try
        {
            var testConnectionString = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Database = databaseName,
                Pooling = false,
            }.ConnectionString;
            await using var context = new UserDataContext(
                new DbContextOptionsBuilder<UserDataContext>()
                    .UseNpgsql(testConnectionString)
                    .Options
            );
            await context.Database.MigrateAsync("20261222215714_AddAppUpdateNotifications");

            await using var connection = new NpgsqlConnection(testConnectionString);
            await connection.OpenAsync();
            // The triggers that enforce foreign keys are off only while the rows are added, so the
            // test needs just the tables it checks.
            await ExecuteAsync(
                connection,
                """
                SET session_replication_role = replica;
                INSERT INTO "RecurringRule" ("ID", "UserID", "AccountID", "MerchantName", "Category",
                    "Subcategory", "Cadence", "StartDate", "EndDate", "IsActive", "AmountMode", "Amount")
                VALUES
                    ('00000000-0000-0000-0000-000000000001', gen_random_uuid(), gen_random_uuid(),
                     'Power Co', 'Bills', 'Electric', '{"version":1,"unit":"Month","interval":1}',
                     '2026-01-15', NULL, TRUE, 'Automatic', -140.55),
                    ('00000000-0000-0000-0000-000000000002', gen_random_uuid(), gen_random_uuid(),
                     NULL, NULL, NULL, '{"version":1,"unit":"Week","interval":2,"mode":"PerUnit"}',
                     '2026-02-28', '2026-12-31', FALSE, 'Fixed', 20);
                INSERT INTO "Transaction" ("ID", "Amount", "Date", "Source", "Notes", "AccountID",
                    "MerchantName", "RecurringRuleID")
                VALUES
                    (gen_random_uuid(), -120, '2026-02-15', 'Manual', '', gen_random_uuid(),
                     'Power Co', '00000000-0000-0000-0000-000000000001'),
                    (gen_random_uuid(), -9, '2026-02-16', 'Manual', 'note', gen_random_uuid(),
                     'Other', NULL);
                SET session_replication_role = DEFAULT;
                """
            );
            var before = await ReadRowsAsync(connection);

            await context.Database.MigrateAsync();

            (await ReadRowsAsync(connection)).Should().Be(before);
            (
                await context.Transactions.CountAsync(transaction =>
                    transaction.RecurringLinkSource != null
                )
            )
                .Should()
                .Be(0);
            (await context.RecurringRules.CountAsync(rule => rule.GracePeriodDays != null))
                .Should()
                .Be(0);
        }
        finally
        {
            await ExecuteAsync(adminConnection, $"DROP DATABASE {databaseName} WITH (FORCE)");
        }

        static async Task<string> ReadRowsAsync(NpgsqlConnection connection)
        {
            await using var command = new NpgsqlCommand(
                """
                SELECT (SELECT jsonb_agg(to_jsonb(r) - 'GracePeriodDays' ORDER BY r."ID")
                        FROM "RecurringRule" r)::text
                    || (SELECT jsonb_agg(to_jsonb(t) - 'RecurringLinkSource' ORDER BY t."ID")
                        FROM "Transaction" t)::text
                """,
                connection
            );
            return (string)(await command.ExecuteScalarAsync())!;
        }
    }

    [SuperuserServiceTests.PostgreSqlFact]
    public async Task MigrateAsync_NormalizeFixedValueText_RewritesUnrecognizedValues()
    {
        const string previousMigration = "20270102001602_AddValueConstraintsToModel";
        var connectionString = Environment.GetEnvironmentVariable(
            "BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING"
        )!;
        var databaseName = $"value_upgrade_{Guid.NewGuid():N}";
        await using var adminConnection = new NpgsqlConnection(connectionString);
        await adminConnection.OpenAsync();
        await ExecuteAsync(adminConnection, $"CREATE DATABASE {databaseName}");

        try
        {
            var testConnectionString = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Database = databaseName,
                Pooling = false,
            }.ConnectionString;
            await using var context = new UserDataContext(
                new DbContextOptionsBuilder<UserDataContext>()
                    .UseNpgsql(testConnectionString)
                    .Options
            );
            await context.Database.MigrateAsync(previousMigration);

            var user = new ApplicationUser { UserName = "user" };
            context.Users.Add(user);
            var institution = new Institution { Name = "Bank", UserID = user.Id };
            context.Institutions.Add(institution);
            var account = new Account
            {
                Name = "Checking",
                UserID = user.Id,
                InstitutionID = institution.ID,
            };
            context.Accounts.Add(account);
            string[] sources = ["simplefin", "LUNCHFLOW", "Plaid", "Manual"];
            var transactions = sources
                .Select(source => new Transaction
                {
                    SyncID = source,
                    Amount = 1,
                    Date = new DateOnly(2026, 1, 1),
                    Source = TransactionSource.Manual,
                    AccountID = account.ID,
                })
                .ToList();
            context.Transactions.AddRange(transactions);
            string[] strategies = ["Snowball", "other"];
            var goals = strategies
                .Select(strategy => new Goal
                {
                    Name = strategy,
                    Amount = 0,
                    InitialAmount = -1,
                    UserID = user.Id,
                })
                .ToList();
            context.Goals.AddRange(goals);
            await context.SaveChangesAsync();

            await context.Database.ExecuteSqlRawAsync(
                """
                UPDATE "Transaction" SET "Source" = "SyncID";
                UPDATE "Goal" SET "PayoffStrategy" = "Name";
                """
            );

            await context.Database.MigrateAsync();

            var migrated = await context
                .Transactions.AsNoTracking()
                .ToDictionaryAsync(t => t.SyncID!, t => t.Source);
            migrated["simplefin"].Should().Be(TransactionSource.SimpleFIN);
            migrated["LUNCHFLOW"].Should().Be(TransactionSource.LunchFlow);
            migrated["Plaid"].Should().Be(TransactionSource.Manual);
            migrated["Manual"].Should().Be(TransactionSource.Manual);
            var migratedGoals = await context
                .Goals.AsNoTracking()
                .ToDictionaryAsync(g => g.Name, g => g.PayoffStrategy);
            migratedGoals["Snowball"].Should().Be(GoalPayoffStrategy.Snowball);
            migratedGoals["other"].Should().BeNull();
        }
        finally
        {
            await ExecuteAsync(adminConnection, $"DROP DATABASE {databaseName} WITH (FORCE)");
        }
    }

    [SuperuserServiceTests.PostgreSqlFact]
    public async Task MigrateAsync_MoveAutoCategorizerModelToTable_KeepsModelsAndDropsLargeObjects()
    {
        const string previousMigration = "20270101073522_AddGoalCategory";
        var connectionString = Environment.GetEnvironmentVariable(
            "BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING"
        )!;
        var databaseName = $"model_upgrade_{Guid.NewGuid():N}";
        await using var adminConnection = new NpgsqlConnection(connectionString);
        await adminConnection.OpenAsync();
        await ExecuteAsync(adminConnection, $"CREATE DATABASE {databaseName}");

        try
        {
            var testConnectionString = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Database = databaseName,
                Pooling = false,
            }.ConnectionString;
            await using var context = new UserDataContext(
                new DbContextOptionsBuilder<UserDataContext>()
                    .UseNpgsql(testConnectionString)
                    .Options
            );
            await context.Database.MigrateAsync(previousMigration);

            var trained = new ApplicationUser { UserName = "trained" };
            var missing = new ApplicationUser { UserName = "missing" };
            var untrained = new ApplicationUser { UserName = "untrained" };
            context.Users.AddRange(trained, missing, untrained);
            await context.SaveChangesAsync();

            await using var connection = new NpgsqlConnection(testConnectionString);
            await connection.OpenAsync();
            // No settings point at the second large object, so the migration must leave it alone.
            await ExecuteAsync(
                connection,
                $"""
                SELECT lo_from_bytea(1001, '\x010203');
                SELECT lo_from_bytea(1002, '\x04');
                INSERT INTO "UserSettings" ("ID", "UserID", "Currency", "DecimalPlaces", "Language",
                    "DateFormat", "BudgetWarningThreshold", "RecurringReminderLeadTimeDays",
                    "ForceSyncLookbackMonths", "DisableBuiltInTransactionCategories",
                    "DisableBuiltInAccountTypes", "DisableBuiltInAssetTypes",
                    "AutoCategorizerMinimumProbabilityPercentage", "EnableAutoCategorizer",
                    "AutoCategorizerModelOID", "AutoCategorizerLastTrained")
                SELECT gen_random_uuid(), id, 'USD', 2, 'default', 'default', 80, 3, 0, FALSE, FALSE,
                    FALSE, 70, enabled, oid, trained_on::date
                FROM (VALUES
                    ('{trained.Id}'::uuid, TRUE, 1001, '2026-01-15'),
                    ('{missing.Id}'::uuid, TRUE, 9999, '2026-01-15'),
                    ('{untrained.Id}'::uuid, FALSE, NULL, NULL)
                ) AS users (id, enabled, oid, trained_on);
                """
            );

            await context.Database.MigrateAsync();

            var model = await context.AutoCategorizerModels.AsNoTracking().SingleAsync();
            model.UserID.Should().Be(trained.Id);
            model.Data.Should().Equal(1, 2, 3);
            var settings = await context
                .UserSettings.AsNoTracking()
                .ToDictionaryAsync(row => row.UserID);
            settings[trained.Id].EnableAutoCategorizer.Should().BeTrue();
            settings[trained.Id].AutoCategorizerLastTrained.Should().Be(new DateOnly(2026, 1, 15));
            settings[missing.Id].EnableAutoCategorizer.Should().BeFalse();
            settings[missing.Id].AutoCategorizerLastTrained.Should().BeNull();
            (await ReadLargeObjectIdsAsync(connection)).Should().Be("1002");

            await context.Database.MigrateAsync(previousMigration);

            await using var restored = new NpgsqlCommand(
                """
                SELECT lo_get("AutoCategorizerModelOID"::oid) FROM "UserSettings"
                WHERE "AutoCategorizerModelOID" IS NOT NULL
                """,
                connection
            );
            ((byte[])(await restored.ExecuteScalarAsync())!).Should().Equal(1, 2, 3);
        }
        finally
        {
            await ExecuteAsync(adminConnection, $"DROP DATABASE {databaseName} WITH (FORCE)");
        }

        static async Task<string> ReadLargeObjectIdsAsync(NpgsqlConnection connection)
        {
            await using var command = new NpgsqlCommand(
                "SELECT string_agg(oid::text, ',' ORDER BY oid) FROM pg_largeobject_metadata",
                connection
            );
            return (string)(await command.ExecuteScalarAsync())!;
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
