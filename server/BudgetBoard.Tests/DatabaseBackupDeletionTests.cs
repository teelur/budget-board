using BudgetBoard.WebAPI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BudgetBoard.IntegrationTests;

public class DatabaseBackupDeletionTests
{
    [Fact]
    public async Task DeleteBackupAsync_RemovesArtifactAndKeepsDeletedRunHistory()
    {
        var directory = CreateDirectory();

        try
        {
            var (catalogStore, backup, artifactPath) = await CreateCompletedBackupAsync(directory);
            var coordinator = CreateCoordinator(catalogStore);

            var deleted = await coordinator.DeleteBackupAsync(backup.Id, CancellationToken.None);

            Assert.True(deleted);
            Assert.False(File.Exists(artifactPath));
            var storedBackup = (await catalogStore.ReadAsync(CancellationToken.None))
                .Runs.Single(run => run.Id == backup.Id);
            Assert.Equal("deleted", storedBackup.Status);
            Assert.Null(storedBackup.ArtifactFileName);
            Assert.Null(storedBackup.Sha256);
            Assert.Equal(backup.SizeBytes, storedBackup.SizeBytes);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task DeleteBackupAsync_DuringMaintenance_PreservesSafetyBackup()
    {
        var directory = CreateDirectory();

        try
        {
            var (catalogStore, backup, artifactPath) = await CreateCompletedBackupAsync(directory);
            var maintenanceMarker = new DatabaseBackupMaintenanceMarker(
                Guid.NewGuid(),
                backup.Id,
                DateTimeOffset.UtcNow
            );
            var coordinator = CreateCoordinator(catalogStore, maintenanceMarker);

            var exception = await Assert.ThrowsAsync<DatabaseBackupServiceException>(() =>
                coordinator.DeleteBackupAsync(backup.Id, CancellationToken.None)
            );

            Assert.Equal("restore_recovery_required", exception.Code);
            Assert.True(File.Exists(artifactPath));
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task DeleteBackupAsync_WhenBackupIsTargetOfQueuedRestore_PreservesArtifact()
    {
        var directory = CreateDirectory();

        try
        {
            var (catalogStore, backup, artifactPath) = await CreateCompletedBackupAsync(directory);
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = Guid.NewGuid(),
                            Operation = "restore",
                            TargetBackupId = backup.Id,
                            Status = "queued",
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );
            var coordinator = CreateCoordinator(catalogStore);

            var exception = await Assert.ThrowsAsync<DatabaseBackupServiceException>(() =>
                coordinator.DeleteBackupAsync(backup.Id, CancellationToken.None)
            );

            Assert.Equal("operation_in_progress", exception.Code);
            Assert.True(File.Exists(artifactPath));
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    private static async Task<(
        DatabaseBackupCatalogStore CatalogStore,
        DatabaseBackupRunData Backup,
        string ArtifactPath
    )> CreateCompletedBackupAsync(string directory)
    {
        var backupId = Guid.NewGuid();
        var artifactPath = Path.Combine(directory, $"{backupId:N}.dump");
        await File.WriteAllTextAsync(artifactPath, "backup archive");
        var backup = new DatabaseBackupRunData
        {
            Id = backupId,
            Operation = "backup",
            Trigger = "manual",
            Status = "completed",
            ArtifactFileName = $"{backupId:N}.dump",
            Sha256 = "backup-hash",
            SizeBytes = 14,
        };
        var catalogStore = new DatabaseBackupCatalogStore(
            new DatabaseBackupOptions { DirectoryPath = directory }
        );
        await catalogStore.UpdateAsync(
            catalog =>
            {
                catalog.Runs.Add(backup);
                return true;
            },
            CancellationToken.None
        );
        return (catalogStore, backup, artifactPath);
    }

    private static DatabaseBackupCoordinator CreateCoordinator(
        DatabaseBackupCatalogStore catalogStore,
        DatabaseBackupMaintenanceMarker? marker = null
    )
    {
        var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
        operationCoordinator
            .Setup(coordinator =>
                coordinator.AcquireExclusiveLongRunningOperationLockAsync(
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable()));
        operationCoordinator
            .Setup(coordinator =>
                coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(() => marker);

        return new DatabaseBackupCoordinator(
            catalogStore,
            operationCoordinator.Object,
            Mock.Of<IPostgresBackupProcess>(),
            Mock.Of<IServiceScopeFactory>(),
            Mock.Of<IStringLocalizer<BudgetBoard.WebAPI.Resources.ApiResponseStrings>>(),
            NullLogger<DatabaseBackupCoordinator>.Instance
        );
    }

    private static string CreateDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void DeleteDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class NoopAsyncDisposable : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
