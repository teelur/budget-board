using Npgsql;

namespace BudgetBoard.WebAPI.Services;

public enum DatabaseOperationLockScope
{
    ApplicationRequests,
    LongRunningOperations,
}

public interface IDatabaseOperationLock
{
    Task<IAsyncDisposable?> TryAcquireSharedAsync(
        DatabaseOperationLockScope scope,
        CancellationToken cancellationToken
    );

    Task<IAsyncDisposable> AcquireSharedAsync(
        DatabaseOperationLockScope scope,
        CancellationToken cancellationToken
    );

    Task<IAsyncDisposable> AcquireExclusiveAsync(
        DatabaseOperationLockScope scope,
        CancellationToken cancellationToken
    );
}

public sealed class DatabaseOperationLock(NpgsqlConnectionStringBuilder connectionString)
    : IDatabaseOperationLock
{
    private const int LockClass = 0x42554242;
    private const int ApplicationRequestLockObject = 0x41505052;
    private const int LongRunningOperationLockObject = 0x44424B50;

    public Task<IAsyncDisposable?> TryAcquireSharedAsync(
        DatabaseOperationLockScope scope,
        CancellationToken cancellationToken
    ) => TryAcquireAsync(scope, isShared: true, cancellationToken);

    public Task<IAsyncDisposable> AcquireSharedAsync(
        DatabaseOperationLockScope scope,
        CancellationToken cancellationToken
    ) => AcquireAsync(scope, isShared: true, cancellationToken);

    public Task<IAsyncDisposable> AcquireExclusiveAsync(
        DatabaseOperationLockScope scope,
        CancellationToken cancellationToken
    ) => AcquireAsync(scope, isShared: false, cancellationToken);

    private async Task<IAsyncDisposable?> TryAcquireAsync(
        DatabaseOperationLockScope scope,
        bool isShared,
        CancellationToken cancellationToken
    )
    {
        var dbConnection = new NpgsqlConnection(connectionString.ConnectionString);
        try
        {
            await dbConnection.OpenAsync(cancellationToken);
            bool acquired;
            await using (
                var command = CreateLockCommand(
                    dbConnection,
                    scope,
                    isShared,
                    tryOnly: true
                )
            )
            {
                acquired = (bool?)await command.ExecuteScalarAsync(cancellationToken) == true;
            }

            if (!acquired)
            {
                await dbConnection.DisposeAsync();
                return null;
            }

            return new DatabaseOperationLockLease(dbConnection, scope, isShared);
        }
        catch
        {
            await dbConnection.DisposeAsync();
            throw;
        }
    }

    private async Task<IAsyncDisposable> AcquireAsync(
        DatabaseOperationLockScope scope,
        bool isShared,
        CancellationToken cancellationToken
    )
    {
        var dbConnection = new NpgsqlConnection(connectionString.ConnectionString);
        try
        {
            await dbConnection.OpenAsync(cancellationToken);
            await using var command = CreateLockCommand(
                dbConnection,
                scope,
                isShared,
                tryOnly: false
            );
            command.CommandTimeout = 0;
            await command.ExecuteNonQueryAsync(cancellationToken);
            return new DatabaseOperationLockLease(dbConnection, scope, isShared);
        }
        catch
        {
            await dbConnection.DisposeAsync();
            throw;
        }
    }

    private static NpgsqlCommand CreateLockCommand(
        NpgsqlConnection dbConnection,
        DatabaseOperationLockScope scope,
        bool isShared,
        bool tryOnly
    )
    {
        var functionName = (isShared, tryOnly) switch
        {
            (true, true) => "pg_try_advisory_lock_shared",
            (true, false) => "pg_advisory_lock_shared",
            (false, true) => "pg_try_advisory_lock",
            (false, false) => "pg_advisory_lock",
        };
        var command = new NpgsqlCommand(
            $"SELECT {functionName}(@lock_class, @lock_object)",
            dbConnection
        );
        command.Parameters.AddWithValue("lock_class", LockClass);
        command.Parameters.AddWithValue(
            "lock_object",
            scope switch
            {
                DatabaseOperationLockScope.ApplicationRequests => ApplicationRequestLockObject,
                DatabaseOperationLockScope.LongRunningOperations => LongRunningOperationLockObject,
                _ => throw new ArgumentOutOfRangeException(nameof(scope)),
            }
        );
        return command;
    }

    private sealed class DatabaseOperationLockLease(
        NpgsqlConnection connection,
        DatabaseOperationLockScope scope,
        bool isShared
    ) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                var functionName = isShared
                    ? "pg_advisory_unlock_shared"
                    : "pg_advisory_unlock";
                await using var command = new NpgsqlCommand(
                    $"SELECT {functionName}(@lock_class, @lock_object)",
                    connection
                );
                command.Parameters.AddWithValue("lock_class", LockClass);
                command.Parameters.AddWithValue(
                    "lock_object",
                    scope switch
                    {
                        DatabaseOperationLockScope.ApplicationRequests =>
                            ApplicationRequestLockObject,
                        DatabaseOperationLockScope.LongRunningOperations =>
                            LongRunningOperationLockObject,
                        _ => throw new ArgumentOutOfRangeException(nameof(scope)),
                    }
                );
                await command.ExecuteNonQueryAsync();
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
