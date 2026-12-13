using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BudgetBoard.IntegrationTests;

public class DatabaseBackupRecoveryTests
{
    [Fact]
    public async Task RecoverInterruptedRestoreAsync_WhenMarkerIsClearedWhileWaiting_SkipsRecovery()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            var marker = new DatabaseBackupMaintenanceMarker(
                Guid.NewGuid(),
                Guid.NewGuid(),
                DateTimeOffset.UtcNow
            );
            DatabaseBackupMaintenanceMarker? currentMarker = marker;
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator => coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => currentMarker);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                    {
                        currentMarker = null;
                        return Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable());
                    }
                );
            var backupProcess = new Mock<IPostgresBackupProcess>();
            var coordinator = new DatabaseBackupCoordinator(
                new DatabaseBackupCatalogStore(new DatabaseBackupOptions { DirectoryPath = directory }),
                operationCoordinator.Object,
                backupProcess.Object,
                Mock.Of<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            await coordinator.RecoverInterruptedRestoreAsync(CancellationToken.None);

            operationCoordinator.Verify(
                item => item.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>()),
                Times.Exactly(2)
            );
            backupProcess.Verify(
                item => item.RestoreBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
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

    private sealed class NoopAsyncDisposable : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
