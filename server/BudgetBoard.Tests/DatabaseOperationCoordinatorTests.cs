using BudgetBoard.WebAPI.Services;
using Moq;

namespace BudgetBoard.IntegrationTests;

public sealed class DatabaseOperationCoordinatorTests
{
    [Fact]
    public async Task TryAcquireLongRunningOperationIfAvailable_WhenMaintenanceMarkerExists_DoesNotAcquireLock()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        var catalogStore = new DatabaseBackupCatalogStore(new DatabaseBackupOptions
        {
            DirectoryPath = directory,
        });
        var operationLock = new Mock<IDatabaseOperationLock>();
        var coordinator = new DatabaseOperationCoordinator(operationLock.Object, catalogStore);

        try
        {
            await catalogStore.WriteMaintenanceMarkerAsync(
                new DatabaseBackupMaintenanceMarker(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow
                ),
                CancellationToken.None
            );

            var lease = await coordinator.TryAcquireLongRunningOperationIfAvailableAsync(
                CancellationToken.None
            );

            Assert.Null(lease);
            operationLock.Verify(
                service =>
                    service.TryAcquireSharedAsync(
                        DatabaseOperationLockScope.LongRunningOperations,
                        It.IsAny<CancellationToken>()
                    ),
                Times.Never
            );
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
