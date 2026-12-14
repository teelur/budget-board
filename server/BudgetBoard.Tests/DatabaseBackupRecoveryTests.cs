using System.Security.Cryptography;
using System.Text;
using BudgetBoard.Database.Data;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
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

    [Fact]
    public async Task RestoreAsync_WhenRecoveryRetryIsQueued_RejectsDuplicateRequest()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        static DatabaseBackupRunData CreateCompletedBackup(string[] migrations)
        {
            var id = Guid.NewGuid();
            return new DatabaseBackupRunData
            {
                Id = id,
                Operation = "backup",
                Trigger = "manual",
                Status = "completed",
                ArtifactFileName = $"{id:N}.dump",
                Sha256 = "backup-hash",
                SizeBytes = 14,
                AppliedMigrations = migrations,
            };
        }

        try
        {
            Directory.CreateDirectory(directory);
            var services = new ServiceCollection();
            services.AddDbContext<UserDataContext>(options =>
                options.UseSqlite("Data Source=:memory:")
            );
            using var serviceProvider = services.BuildServiceProvider();
            await using var scope = serviceProvider.CreateAsyncScope();
            var migrations = scope
                .ServiceProvider.GetRequiredService<UserDataContext>()
                .Database.GetMigrations()
                .ToArray();

            var targetBackup = CreateCompletedBackup(migrations);
            var safetyBackup = CreateCompletedBackup(migrations);
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(targetBackup);
                    catalog.Runs.Add(safetyBackup);
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = Guid.NewGuid(),
                            Operation = "restore",
                            TargetBackupId = targetBackup.Id,
                            Status = "recovery_required",
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            var marker = new DatabaseBackupMaintenanceMarker(
                Guid.NewGuid(),
                safetyBackup.Id,
                DateTimeOffset.UtcNow
            );
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator.SetupGet(item => item.MaintenanceMarkerExists).Returns(true);
            operationCoordinator
                .Setup(item => item.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(marker);
            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                Mock.Of<IPostgresBackupProcess>(),
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            var retry = await coordinator.RestoreAsync(
                targetBackup.Id,
                Guid.NewGuid(),
                "RESTORE",
                CancellationToken.None
            );
            Assert.NotNull(retry);
            Assert.Equal("queued", retry.Status);

            var exception = await Assert.ThrowsAsync<DatabaseBackupServiceException>(() =>
                coordinator.RestoreAsync(
                    targetBackup.Id,
                    Guid.NewGuid(),
                    "RESTORE",
                    CancellationToken.None
                )
            );

            Assert.Equal("operation_in_progress", exception.Code);
            var restoreRuns = (await catalogStore.ReadAsync(CancellationToken.None))
                .Runs.Where(run => run.Operation == "restore")
                .ToArray();
            Assert.Equal(2, restoreRuns.Length);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task RestoreBackupAsync_WhenTargetRestoreFails_UsesPersistedSafetyBackupForRecovery()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        await using var sqliteConnection = new SqliteConnection("Data Source=:memory:");
        await sqliteConnection.OpenAsync();

        try
        {
            var dbOptions = new DbContextOptionsBuilder<UserDataContext>()
                .UseSqlite(sqliteConnection)
                .Options;
            await using (var setupContext = new UserDataContext(dbOptions))
            {
                var migrations = setupContext.Database.GetMigrations().ToArray();
                await setupContext.Database.EnsureCreatedAsync();
                await setupContext.Database.ExecuteSqlRawAsync(
                    """
                    CREATE TABLE "__EFMigrationsHistory" (
                        "MigrationId" TEXT NOT NULL PRIMARY KEY,
                        "ProductVersion" TEXT NOT NULL
                    )
                    """
                );
                foreach (var migration in migrations)
                {
                    await setupContext.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                        VALUES ({migration}, '11.0.0')
                        """
                    );
                }
                Assert.Empty(await setupContext.Database.GetPendingMigrationsAsync());
            }

            var targetBackupId = Guid.NewGuid();
            var restoreRun = new DatabaseBackupRunData
            {
                Id = Guid.NewGuid(),
                TargetBackupId = targetBackupId,
                Operation = "restore",
                Status = "running",
            };
            const string targetContents = "target backup";
            var targetPath = Path.Combine(directory, $"{targetBackupId:N}.dump");
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(targetPath, targetContents);
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = targetBackupId,
                            Operation = "backup",
                            Status = "completed",
                            ArtifactFileName = $"{targetBackupId:N}.dump",
                            Sha256 = Convert.ToHexString(
                                SHA256.HashData(Encoding.UTF8.GetBytes(targetContents))
                            ),
                        }
                    );
                    catalog.Runs.Add(restoreRun);
                    return true;
                },
                CancellationToken.None
            );

            var services = new ServiceCollection();
            services.AddDbContext<UserDataContext>(options => options.UseSqlite(sqliteConnection));
            services.AddScoped<DatabaseRestoreSessionInvalidator>();
            using var serviceProvider = services.BuildServiceProvider();

            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator => coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync((DatabaseBackupMaintenanceMarker?)null);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.WriteMaintenanceMarkerAsync(
                        It.IsAny<DatabaseBackupMaintenanceMarker>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(Task.CompletedTask);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ClearMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .Returns(Task.CompletedTask);

            var restoredPaths = new List<string>();
            var backupProcess = new Mock<IPostgresBackupProcess>();
            backupProcess
                .Setup(process =>
                    process.CreateBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
                )
                .Returns((string path, CancellationToken token) =>
                    File.WriteAllTextAsync(path, "safety backup", token)
                );
            backupProcess
                .Setup(process =>
                    process.ValidateBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
                )
                .Returns(Task.CompletedTask);
            backupProcess
                .Setup(process =>
                    process.RestoreBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
                )
                .Returns((string path, CancellationToken _) =>
                {
                    restoredPaths.Add(path);
                    return restoredPaths.Count == 1
                        ? Task.FromException(
                            new DbUpdateConcurrencyException(
                                "Simulated restore failure: sensitive-test-marker"
                            )
                        )
                        : Task.CompletedTask;
                });

            var logger = new CapturingLogger<DatabaseBackupCoordinator>();
            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                backupProcess.Object,
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                logger
            );

            var exception = await Assert.ThrowsAsync<DatabaseBackupServiceException>(() =>
                coordinator.RestoreBackupAsync(restoreRun, CancellationToken.None)
            );

            Assert.Equal(2, restoredPaths.Count);
            Assert.Equal("restore_failed_recovered", exception.Code);
            var restoreFailureLog = Assert.Single(
                logger.Messages,
                message =>
                    message.Contains(
                        $"Database restore run {restoreRun.Id} failed",
                        StringComparison.Ordinal
                    )
            );
            Assert.Contains("restore_backup", restoreFailureLog, StringComparison.Ordinal);
            Assert.Contains(
                "database_concurrency_conflict",
                restoreFailureLog,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain(
                "sensitive-test-marker",
                string.Join(Environment.NewLine, logger.Messages),
                StringComparison.Ordinal
            );
            Assert.Equal(targetPath, restoredPaths[0]);
            var savedSafetyBackup = (await catalogStore.ReadAsync(CancellationToken.None))
                .Runs.Single(run => run.Trigger == "pre_restore");
            Assert.Equal(
                Path.Combine(directory, savedSafetyBackup.ArtifactFileName!),
                restoredPaths[1]
            );
            operationCoordinator.Verify(
                item => item.ClearMaintenanceMarkerAsync(It.IsAny<CancellationToken>()),
                Times.Once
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

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        void ILogger.Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Messages.Add(formatter(state, exception));
    }
}
