using BudgetBoard.Database.Data;
using BudgetBoard.Service.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Npgsql;

namespace BudgetBoard.WebAPI.Services;

public sealed class DatabaseMigrationRunner(
    ILogger<DatabaseMigrationRunner> logger,
    IStringLocalizer<LogStrings> logLocalizer
)
{
    private const string InvalidPasswordSqlState = "28P01";
    private const int LockLookupTimeoutSeconds = 5;

    public async Task<bool> RunAsync(
        UserDataContext dbContext,
        CancellationToken cancellationToken = default
    )
    {
        return await RunAsync(
            dbContext.Database.MigrateAsync,
            token => FindLockHoldersAsync(dbContext, token),
            cancellationToken
        );
    }

    public async Task<bool> RunAsync(
        Func<CancellationToken, Task> migrateAsync,
        Func<CancellationToken, Task<IReadOnlyList<DatabaseLockHolder>>> findLockHoldersAsync,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            await migrateAsync(cancellationToken);
            logger.LogInformation("{LogMessage}", logLocalizer["DatabaseMigrationCompletedLog"]);
            return true;
        }
        catch (Exception exception) when (IsInvalidPasswordException(exception))
        {
            logger.LogCritical(
                "{LogMessage}",
                logLocalizer["DatabaseMigrationInvalidCredentialsLog"]
            );
            return false;
        }
        catch (Exception exception)
        {
            logger.LogCritical(
                exception,
                "{LogMessage}",
                logLocalizer["DatabaseMigrationFailedLog"]
            );
            if (IsTimeoutException(exception))
            {
                await LogLockHoldersAsync(findLockHoldersAsync, cancellationToken);
            }

            return false;
        }
    }

    private async Task LogLockHoldersAsync(
        Func<CancellationToken, Task<IReadOnlyList<DatabaseLockHolder>>> findLockHoldersAsync,
        CancellationToken cancellationToken
    )
    {
        try
        {
            foreach (var holder in await findLockHoldersAsync(cancellationToken))
            {
                logger.LogCritical(
                    "{LogMessage}",
                    logLocalizer[
                        "DatabaseMigrationLockHolderLog",
                        holder.ProcessId,
                        ValueOrUnknown(holder.ApplicationName),
                        ValueOrUnknown(holder.ClientAddress),
                        ValueOrUnknown(holder.State),
                        ValueOrUnknown(holder.TransactionStartedAt?.ToString("u"))
                    ]
                );
            }
        }
        catch (Exception exception)
        {
            // Diagnostics must not hide the migration failure that was already logged.
            logger.LogWarning(
                exception,
                "{LogMessage}",
                logLocalizer["DatabaseMigrationLockLookupFailedLog"]
            );
        }
    }

    // Reports sessions holding locks on non-system tables. Query text is deliberately left out
    // because it can contain financial data.
    private static async Task<IReadOnlyList<DatabaseLockHolder>> FindLockHoldersAsync(
        UserDataContext dbContext,
        CancellationToken cancellationToken
    )
    {
        dbContext.Database.SetCommandTimeout(LockLookupTimeoutSeconds);
        return await dbContext
            .Database.SqlQuery<DatabaseLockHolder>(
                $"""
                SELECT
                    activity.pid AS "ProcessId",
                    activity.application_name AS "ApplicationName",
                    host(activity.client_addr) AS "ClientAddress",
                    activity.state AS "State",
                    activity.xact_start AS "TransactionStartedAt"
                FROM pg_stat_activity AS activity
                WHERE activity.pid <> pg_backend_pid()
                    AND EXISTS (
                        SELECT 1
                        FROM pg_locks AS locks
                        JOIN pg_class AS tables ON tables.oid = locks.relation
                        JOIN pg_namespace AS schemas ON schemas.oid = tables.relnamespace
                        WHERE locks.pid = activity.pid
                            AND locks.granted
                            AND locks.database = (
                                SELECT oid FROM pg_database WHERE datname = current_database()
                            )
                            AND tables.relkind IN ('r', 'p')
                            AND schemas.nspname NOT IN ('pg_catalog', 'information_schema')
                    )
                ORDER BY activity.xact_start
                """
            )
            .ToListAsync(cancellationToken);
    }

    private static string ValueOrUnknown(string? value) =>
        string.IsNullOrEmpty(value) ? "unknown" : value;

    private static bool IsTimeoutException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is TimeoutException)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInvalidPasswordException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: InvalidPasswordSqlState })
            {
                return true;
            }
        }

        return false;
    }
}

public sealed record DatabaseLockHolder(
    int ProcessId,
    string? ApplicationName,
    string? ClientAddress,
    string? State,
    DateTime? TransactionStartedAt
);
