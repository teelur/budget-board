namespace BudgetBoard.WebAPI.Services;

public interface IDatabaseOperationCoordinator
{
    bool MaintenanceMarkerExists { get; }

    Task<IAsyncDisposable?> TryAcquireApplicationRequestLockAsync(
        CancellationToken cancellationToken
    );

    Task<IAsyncDisposable> AcquireLongRunningOperationLockAsync(
        CancellationToken cancellationToken
    );

    Task<IAsyncDisposable?> AcquireLongRunningOperationIfAvailableAsync(
        CancellationToken cancellationToken
    );

    Task<IAsyncDisposable?> TryAcquireLongRunningOperationIfAvailableAsync(
        CancellationToken cancellationToken
    );

    Task<IAsyncDisposable> AcquireExclusiveLongRunningOperationLockAsync(
        CancellationToken cancellationToken
    );

    Task<IAsyncDisposable> AcquireExclusiveDatabaseOperationLocksAsync(
        CancellationToken cancellationToken
    );

    Task<DatabaseBackupMaintenanceMarker?> ReadMaintenanceMarkerAsync(
        CancellationToken cancellationToken
    );

    Task WriteMaintenanceMarkerAsync(
        DatabaseBackupMaintenanceMarker marker,
        CancellationToken cancellationToken
    );

    Task ClearMaintenanceMarkerAsync(CancellationToken cancellationToken);
}

public sealed class DatabaseOperationCoordinator(
    IDatabaseOperationLock operationLock,
    DatabaseBackupCatalogStore catalogStore
) : IDatabaseOperationCoordinator
{
    public bool MaintenanceMarkerExists => catalogStore.MaintenanceMarkerExists;

    public Task<IAsyncDisposable?> TryAcquireApplicationRequestLockAsync(
        CancellationToken cancellationToken
    ) =>
        operationLock.TryAcquireSharedAsync(
            DatabaseOperationLockScope.ApplicationRequests,
            cancellationToken
        );

    public Task<IAsyncDisposable> AcquireLongRunningOperationLockAsync(
        CancellationToken cancellationToken
    ) =>
        operationLock.AcquireSharedAsync(
            DatabaseOperationLockScope.LongRunningOperations,
            cancellationToken
        );

    public async Task<IAsyncDisposable?> AcquireLongRunningOperationIfAvailableAsync(
        CancellationToken cancellationToken
    )
    {
        var lease = await AcquireLongRunningOperationLockAsync(cancellationToken);
        if (!MaintenanceMarkerExists)
        {
            return lease;
        }

        await lease.DisposeAsync();
        return null;
    }

    public async Task<IAsyncDisposable?> TryAcquireLongRunningOperationIfAvailableAsync(
        CancellationToken cancellationToken
    )
    {
        if (MaintenanceMarkerExists)
        {
            return null;
        }

        var lease = await operationLock.TryAcquireSharedAsync(
            DatabaseOperationLockScope.LongRunningOperations,
            cancellationToken
        );
        if (lease is null || !MaintenanceMarkerExists)
        {
            return lease;
        }

        await lease.DisposeAsync();
        return null;
    }

    public Task<IAsyncDisposable> AcquireExclusiveLongRunningOperationLockAsync(
        CancellationToken cancellationToken
    ) =>
        operationLock.AcquireExclusiveAsync(
            DatabaseOperationLockScope.LongRunningOperations,
            cancellationToken
        );

    public async Task<IAsyncDisposable> AcquireExclusiveDatabaseOperationLocksAsync(
        CancellationToken cancellationToken
    )
    {
        var applicationLock = await operationLock.AcquireExclusiveAsync(
            DatabaseOperationLockScope.ApplicationRequests,
            cancellationToken
        );
        try
        {
            var longRunningLock = await operationLock.AcquireExclusiveAsync(
                DatabaseOperationLockScope.LongRunningOperations,
                cancellationToken
            );
            return new DatabaseOperationLockPair(applicationLock, longRunningLock);
        }
        catch
        {
            await applicationLock.DisposeAsync();
            throw;
        }
    }

    public Task<DatabaseBackupMaintenanceMarker?> ReadMaintenanceMarkerAsync(
        CancellationToken cancellationToken
    ) => catalogStore.ReadMaintenanceMarkerAsync(cancellationToken);

    public Task WriteMaintenanceMarkerAsync(
        DatabaseBackupMaintenanceMarker marker,
        CancellationToken cancellationToken
    ) => catalogStore.WriteMaintenanceMarkerAsync(marker, cancellationToken);

    public Task ClearMaintenanceMarkerAsync(CancellationToken cancellationToken) =>
        catalogStore.ClearMaintenanceMarkerAsync(cancellationToken);

    private sealed class DatabaseOperationLockPair(
        IAsyncDisposable applicationLock,
        IAsyncDisposable longRunningLock
    ) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await longRunningLock.DisposeAsync();
            }
            finally
            {
                await applicationLock.DisposeAsync();
            }
        }
    }
}
