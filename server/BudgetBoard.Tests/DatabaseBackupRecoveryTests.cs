using System.Security.Cryptography;
using System.Text;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BudgetBoard.IntegrationTests;

public class DatabaseBackupRecoveryTests
{
    [Fact]
    public async Task ProcessNextQueuedRunAsync_DispatchesFailureAfterReleasingOperationLock()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            Directory.CreateDirectory(directory);
            var runId = Guid.NewGuid();
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = runId,
                            Operation = "backup",
                            Trigger = "manual",
                            Status = "queued",
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            var lockReleased = false;
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveLongRunningOperationLockAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                        Task.FromResult<IAsyncDisposable>(
                            new CallbackAsyncDisposable(() => lockReleased = true)
                        )
                );

            var scopeCreationCount = 0;
            var firstScopeCreatedWhileLocked = false;
            var failureDispatchStartedAfterLockRelease = false;
            var serviceScopeFactory = new Mock<IServiceScopeFactory>();
            serviceScopeFactory
                .Setup(factory => factory.CreateScope())
                .Callback(() =>
                {
                    scopeCreationCount++;
                    if (scopeCreationCount == 1)
                    {
                        firstScopeCreatedWhileLocked = !lockReleased;
                    }
                    else if (scopeCreationCount == 2)
                    {
                        failureDispatchStartedAfterLockRelease = lockReleased;
                    }
                })
                .Throws<InvalidOperationException>();

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                Mock.Of<IPostgresBackupProcess>(),
                serviceScopeFactory.Object,
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            Assert.True(await coordinator.ProcessNextQueuedRunAsync(CancellationToken.None));

            Assert.True(firstScopeCreatedWhileLocked);
            Assert.Equal(2, scopeCreationCount);
            Assert.True(failureDispatchStartedAfterLockRelease);
            Assert.True(lockReleased);
            var failedRun = (await catalogStore.ReadAsync(CancellationToken.None)).Runs.Single();
            Assert.Equal("failed", failedRun.Status);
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
    public async Task CreateManualBackupAsync_WhenMaintenanceMarkerExists_RejectsRequest()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
                .Returns(true);
            var coordinator = new DatabaseBackupCoordinator(
                new DatabaseBackupCatalogStore(
                    new DatabaseBackupOptions { DirectoryPath = directory }
                ),
                operationCoordinator.Object,
                Mock.Of<IPostgresBackupProcess>(),
                Mock.Of<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            var exception = await Assert.ThrowsAsync<DatabaseBackupServiceException>(() =>
                coordinator.CreateManualBackupAsync(Guid.NewGuid(), CancellationToken.None)
            );

            Assert.Equal("restore_recovery_required", exception.Code);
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
    public async Task ProcessNextQueuedRunAsync_DuringMaintenanceProcessesRestoreBeforeBackup()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            Directory.CreateDirectory(directory);
            var now = DateTimeOffset.UtcNow;
            var backupRunId = Guid.NewGuid();
            var restoreRunId = Guid.NewGuid();
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = backupRunId,
                            Operation = "backup",
                            Trigger = "manual",
                            Status = "queued",
                            CreatedAt = now.AddMinutes(-1),
                        }
                    );
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = restoreRunId,
                            Operation = "restore",
                            TargetBackupId = Guid.NewGuid(),
                            Status = "queued",
                            CreatedAt = now,
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
                .Returns(true);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                        Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable())
                );
            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                Mock.Of<IPostgresBackupProcess>(),
                Mock.Of<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            Assert.True(await coordinator.ProcessNextQueuedRunAsync(CancellationToken.None));

            var runs = (await catalogStore.ReadAsync(CancellationToken.None)).Runs;
            Assert.Equal("queued", runs.Single(run => run.Id == backupRunId).Status);
            Assert.Equal("failed", runs.Single(run => run.Id == restoreRunId).Status);
            operationCoordinator.Verify(
                item =>
                    item.AcquireExclusiveLongRunningOperationLockAsync(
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
    public async Task RecoverInterruptedRestoreAsync_DispatchesFailureAfterReleasingOperationLock()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            Directory.CreateDirectory(directory);
            var restoreRunId = Guid.NewGuid();
            var marker = new DatabaseBackupMaintenanceMarker(
                restoreRunId,
                Guid.NewGuid(),
                DateTimeOffset.UtcNow
            );
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = restoreRunId,
                            Operation = "restore",
                            Status = "recovery_required",
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            var lockReleased = false;
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .ReturnsAsync(marker);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                        Task.FromResult<IAsyncDisposable>(
                            new CallbackAsyncDisposable(() => lockReleased = true)
                        )
                );

            var dispatchStartedAfterLockRelease = false;
            var serviceScopeFactory = new Mock<IServiceScopeFactory>();
            serviceScopeFactory
                .Setup(factory => factory.CreateScope())
                .Callback(() => dispatchStartedAfterLockRelease = lockReleased)
                .Throws<InvalidOperationException>();

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                Mock.Of<IPostgresBackupProcess>(),
                serviceScopeFactory.Object,
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            await coordinator.RecoverInterruptedRestoreAsync(CancellationToken.None);

            Assert.True(dispatchStartedAfterLockRelease);
            Assert.True(lockReleased);
            var failedRun = (await catalogStore.ReadAsync(CancellationToken.None)).Runs.Single();
            Assert.Equal("recovery_required", failedRun.Status);
            Assert.Equal("safety_backup_unavailable", failedRun.FailureCode);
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
    public async Task RestoreAsync_WhenInterruptedRestoreRecoveryIsRunning_RejectsRetry()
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
            var restoreRun = new DatabaseBackupRunData
            {
                Id = Guid.NewGuid(),
                Operation = "restore",
                TargetBackupId = targetBackup.Id,
                Status = "recovery_required",
            };
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(targetBackup);
                    catalog.Runs.Add(safetyBackup);
                    catalog.Runs.Add(restoreRun);
                    return true;
                },
                CancellationToken.None
            );

            DatabaseBackupMaintenanceMarker? currentMarker = new(
                restoreRun.Id,
                safetyBackup.Id,
                DateTimeOffset.UtcNow
            );
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .SetupGet(item => item.MaintenanceMarkerExists)
                .Returns(() => currentMarker is not null);
            operationCoordinator
                .Setup(item => item.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => currentMarker);
            var recoveryLockAcquisitionStarted = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var releaseRecoveryLock = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            operationCoordinator
                .Setup(item =>
                    item.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(async (CancellationToken _) =>
                {
                    recoveryLockAcquisitionStarted.SetResult(true);
                    await releaseRecoveryLock.Task;
                    return new NoopAsyncDisposable();
                });

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                Mock.Of<IPostgresBackupProcess>(),
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            var recoveryTask = coordinator.RecoverInterruptedRestoreAsync(CancellationToken.None);
            try
            {
                await recoveryLockAcquisitionStarted.Task;
                var exception = await Assert.ThrowsAsync<DatabaseBackupServiceException>(() =>
                    coordinator.RestoreAsync(
                        targetBackup.Id,
                        Guid.NewGuid(),
                        "RESTORE",
                        CancellationToken.None
                    )
                );

                Assert.Equal("operation_in_progress", exception.Code);
                Assert.Single(
                    (await catalogStore.ReadAsync(CancellationToken.None)).Runs,
                    run => run.Operation == "restore"
                );
            }
            finally
            {
                currentMarker = null;
                releaseRecoveryLock.TrySetResult(true);
                await recoveryTask;
            }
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
            await MarkAllMigrationsAppliedAsync(sqliteConnection);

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RestoreBackupAsync_WhenClearingMaintenanceMarkerFails_DoesNotRollBackAndProtectsSafetyBackup(
        bool recoveryClearFailsAfterRemovingMarker
    )
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        await using var sqliteConnection = new SqliteConnection("Data Source=:memory:");
        await sqliteConnection.OpenAsync();

        try
        {
            await MarkAllMigrationsAppliedAsync(sqliteConnection);

            var targetBackupId = Guid.NewGuid();
            var restoreRun = new DatabaseBackupRunData
            {
                Id = Guid.NewGuid(),
                TargetBackupId = targetBackupId,
                Operation = "restore",
                Status = "running",
            };
            const string targetContents = "target backup";
            var safetyBackupId = Guid.NewGuid();
            const string safetyContents = "old safety backup";
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(
                Path.Combine(directory, $"{targetBackupId:N}.dump"),
                targetContents
            );
            var safetyPath = Path.Combine(directory, $"{safetyBackupId:N}.dump");
            await File.WriteAllTextAsync(safetyPath, safetyContents);
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Settings.RetentionCount = 1;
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
                            CompletedAt = DateTimeOffset.UtcNow,
                        }
                    );
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = safetyBackupId,
                            Operation = "backup",
                            Trigger = "pre_restore",
                            Status = "completed",
                            ArtifactFileName = $"{safetyBackupId:N}.dump",
                            Sha256 = Convert.ToHexString(
                                SHA256.HashData(Encoding.UTF8.GetBytes(safetyContents))
                            ),
                            CompletedAt = DateTimeOffset.UtcNow.AddDays(-30),
                        }
                    );
                    catalog.Runs.Add(restoreRun);
                    return true;
                },
                CancellationToken.None
            );
            var initialMarker = new DatabaseBackupMaintenanceMarker(
                restoreRun.Id,
                safetyBackupId,
                DateTimeOffset.UtcNow.AddDays(-30)
            );

            var services = new ServiceCollection();
            services.AddDbContext<UserDataContext>(options =>
                options
                    .UseSqlite(sqliteConnection)
                    // The SQLite test model differs from the Npgsql migration snapshot; the
                    // migration history is seeded above, so the restore's migrate step is a no-op.
                    .ConfigureWarnings(warnings =>
                        warnings.Ignore(RelationalEventId.PendingModelChangesWarning)
                    )
            );
            services.AddScoped<DatabaseRestoreSessionInvalidator>();
            using var serviceProvider = services.BuildServiceProvider();

            DatabaseBackupMaintenanceMarker? currentMarker = initialMarker;
            var clearAttempts = 0;
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .ReturnsAsync(() => currentMarker);
            operationCoordinator
                .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
                .Returns(() => currentMarker is not null);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.WriteMaintenanceMarkerAsync(
                        It.IsAny<DatabaseBackupMaintenanceMarker>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .Callback(
                    (DatabaseBackupMaintenanceMarker marker, CancellationToken _) =>
                        currentMarker = marker
                )
                .Returns(Task.CompletedTask);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ClearMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .Returns(() =>
                {
                    clearAttempts++;
                    if (recoveryClearFailsAfterRemovingMarker)
                    {
                        currentMarker = null;
                    }

                    return Task.FromException(
                        new IOException("Simulated marker clear failure")
                    );
                });

            var backupProcess = new Mock<IPostgresBackupProcess>();
            backupProcess
                .Setup(process =>
                    process.CreateBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
                )
                .Returns(
                    (string path, CancellationToken _) =>
                        File.WriteAllTextAsync(path, "safety backup")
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
                .Returns(Task.CompletedTask);

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                backupProcess.Object,
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            await coordinator.RestoreBackupAsync(restoreRun, CancellationToken.None);
            Assert.Equal(recoveryClearFailsAfterRemovingMarker, currentMarker is null);
            Assert.Equal(1, clearAttempts);
            var storedRestoreRun = (
                await catalogStore.ReadAsync(CancellationToken.None)
            ).Runs.Single(run => run.Id == restoreRun.Id);
            Assert.Equal("completed", storedRestoreRun.Status);
            Assert.NotNull(storedRestoreRun.RestoreTargetAppliedAt);
            Assert.Null(storedRestoreRun.SessionInvalidationFailureCode);
            Assert.Null(storedRestoreRun.SessionInvalidationPendingAt);
            var storedSafetyBackup = (
                await catalogStore.ReadAsync(CancellationToken.None)
            ).Runs.Single(run => run.Id == safetyBackupId);
            if (recoveryClearFailsAfterRemovingMarker)
            {
                Assert.Equal("expired", storedSafetyBackup.Status);
                Assert.Null(storedSafetyBackup.ArtifactFileName);
                Assert.False(File.Exists(safetyPath));
            }
            else
            {
                Assert.Equal("completed", storedSafetyBackup.Status);
                Assert.Equal($"{safetyBackupId:N}.dump", storedSafetyBackup.ArtifactFileName);
                Assert.True(File.Exists(safetyPath));
            }
            backupProcess.Verify(
                process =>
                    process.RestoreBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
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

    [Fact]
    public async Task RestoreBackupAsync_WhenInvalidationFails_RetriesPendingStepWithoutRollingBack()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        await using var sqliteConnection = new SqliteConnection("Data Source=:memory:");
        await sqliteConnection.OpenAsync();

        try
        {
            await MarkAllMigrationsAppliedAsync(sqliteConnection);

            var targetBackupId = Guid.NewGuid();
            var restoreRun = new DatabaseBackupRunData
            {
                Id = Guid.NewGuid(),
                TargetBackupId = targetBackupId,
                Operation = "restore",
                Status = "running",
            };
            const string targetContents = "target backup";
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(
                Path.Combine(directory, $"{targetBackupId:N}.dump"),
                targetContents
            );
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
            services.AddDbContext<UserDataContext>(options =>
                options
                    .UseSqlite(sqliteConnection)
                    .ConfigureWarnings(warnings =>
                        warnings.Ignore(RelationalEventId.PendingModelChangesWarning)
                    )
            );
            var invalidationAttempts = 0;
            services.AddScoped<DatabaseRestoreSessionInvalidator>(provider =>
            {
                if (++invalidationAttempts == 1)
                {
                    throw new InvalidOperationException(
                        "Simulated session invalidation failure"
                    );
                }

                return new DatabaseRestoreSessionInvalidator(
                    provider.GetRequiredService<UserDataContext>()
                );
            });
            using var serviceProvider = services.BuildServiceProvider();

            DatabaseBackupMaintenanceMarker? currentMarker = null;
            var invalidationAttemptsAtMarkerClear = 0;
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .ReturnsAsync(() => currentMarker);
            operationCoordinator
                .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
                .Returns(() => currentMarker is not null);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                        Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable())
                );
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveLongRunningOperationLockAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                        Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable())
                );
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.WriteMaintenanceMarkerAsync(
                        It.IsAny<DatabaseBackupMaintenanceMarker>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .Callback(
                    (DatabaseBackupMaintenanceMarker marker, CancellationToken _) =>
                        currentMarker = marker
                )
                .Returns(Task.CompletedTask);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ClearMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .Returns(() =>
                {
                    invalidationAttemptsAtMarkerClear = invalidationAttempts;
                    currentMarker = null;
                    return Task.CompletedTask;
                });

            var backupProcess = new Mock<IPostgresBackupProcess>();
            backupProcess
                .Setup(process =>
                    process.CreateBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
                )
                .Returns(
                    (string path, CancellationToken _) =>
                        File.WriteAllTextAsync(path, "safety backup")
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
                .Returns(Task.CompletedTask);

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                backupProcess.Object,
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            var exception = await Assert.ThrowsAsync<DatabaseBackupServiceException>(() =>
                coordinator.RestoreBackupAsync(restoreRun, CancellationToken.None)
            );
            Assert.Equal("restore_session_invalidation_required", exception.Code);
            Assert.NotNull(currentMarker);
            Assert.Equal(1, invalidationAttempts);
            Assert.Equal(0, invalidationAttemptsAtMarkerClear);
            operationCoordinator.Verify(
                item => item.ClearMaintenanceMarkerAsync(It.IsAny<CancellationToken>()),
                Times.Never
            );
            backupProcess.Verify(
                process =>
                    process.RestoreBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Once
            );
            var pendingRun = (await catalogStore.ReadAsync(CancellationToken.None)).Runs.Single(
                run => run.Id == restoreRun.Id
            );
            Assert.Equal("recovery_required", pendingRun.Status);
            Assert.NotNull(pendingRun.SessionInvalidationPendingAt);
            Assert.Null(pendingRun.SessionInvalidationFailureCode);

            await coordinator.RecoverInterruptedRestoreAsync(CancellationToken.None);

            Assert.NotNull(currentMarker);
            Assert.Equal(1, invalidationAttempts);
            backupProcess.Verify(
                process =>
                    process.RestoreBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Once
            );

            await coordinator.ReconcileInterruptedOperationsAsync(CancellationToken.None);

            operationCoordinator.Verify(
                item =>
                    item.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    ),
                Times.Exactly(2)
            );
            Assert.Equal(2, invalidationAttempts);
            Assert.Equal(2, invalidationAttemptsAtMarkerClear);
            Assert.Null(currentMarker);
            operationCoordinator.Verify(
                item => item.ClearMaintenanceMarkerAsync(It.IsAny<CancellationToken>()),
                Times.Once
            );
            var storedRestoreRun = (await catalogStore.ReadAsync(CancellationToken.None)).Runs
                .Single(run => run.Id == restoreRun.Id);
            Assert.Equal("completed", storedRestoreRun.Status);
            Assert.Null(storedRestoreRun.FailureCode);
            Assert.Null(storedRestoreRun.SessionInvalidationPendingAt);
            backupProcess.Verify(
                process =>
                    process.RestoreBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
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

    [Fact]
    public async Task RestoreBackupAsync_ClearsMaintenanceMarkerAfterSessionInvalidationCompletes()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        await using var sqliteConnection = new SqliteConnection("Data Source=:memory:");
        await sqliteConnection.OpenAsync();

        try
        {
            await MarkAllMigrationsAppliedAsync(sqliteConnection);

            var sessionUserId = Guid.NewGuid();
            const string originalSecurityStamp = "before-restore";
            await using (var setupContext = new UserDataContext(
                new DbContextOptionsBuilder<UserDataContext>().UseSqlite(sqliteConnection).Options
            ))
            {
                setupContext.Users.Add(
                    new ApplicationUser
                    {
                        Id = sessionUserId,
                        UserName = "restore-session",
                        SecurityStamp = originalSecurityStamp,
                    }
                );
                await setupContext.SaveChangesAsync();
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
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(
                Path.Combine(directory, $"{targetBackupId:N}.dump"),
                targetContents
            );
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
            services.AddDbContext<UserDataContext>(options =>
                options
                    .UseSqlite(sqliteConnection)
                    // The SQLite test model differs from the Npgsql migration snapshot; the
                    // migration history is seeded above, so the restore's migrate step is a no-op.
                    .ConfigureWarnings(warnings =>
                        warnings.Ignore(RelationalEventId.PendingModelChangesWarning)
                    )
            );
            services.AddScoped<DatabaseRestoreSessionInvalidator>();
            using var serviceProvider = services.BuildServiceProvider();

            DatabaseBackupMaintenanceMarker? currentMarker = null;
            string? securityStampAtMarkerClear = null;
            string? runStatusAtMarkerClear = null;
            DateTimeOffset? pendingInvalidationAtMarkerClear = null;
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .ReturnsAsync(() => currentMarker);
            operationCoordinator
                .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
                .Returns(() => currentMarker is not null);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.WriteMaintenanceMarkerAsync(
                        It.IsAny<DatabaseBackupMaintenanceMarker>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .Callback(
                    (DatabaseBackupMaintenanceMarker marker, CancellationToken _) =>
                        currentMarker = marker
                )
                .Returns(Task.CompletedTask);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ClearMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .Returns(async () =>
                {
                    currentMarker = null;
                    await using var scope = serviceProvider.CreateAsyncScope();
                    securityStampAtMarkerClear = await scope.ServiceProvider
                        .GetRequiredService<UserDataContext>()
                        .Users.Where(user => user.Id == sessionUserId)
                        .Select(user => user.SecurityStamp)
                        .SingleAsync();
                    var runAtMarkerClear = (
                        await catalogStore.ReadAsync(CancellationToken.None)
                    ).Runs.Single(run => run.Id == restoreRun.Id);
                    runStatusAtMarkerClear = runAtMarkerClear.Status;
                    pendingInvalidationAtMarkerClear =
                        runAtMarkerClear.SessionInvalidationPendingAt;
                });

            var backupProcess = new Mock<IPostgresBackupProcess>();
            backupProcess
                .Setup(process =>
                    process.CreateBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
                )
                .Returns(
                    (string path, CancellationToken _) =>
                        File.WriteAllTextAsync(path, "safety backup")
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
                .Returns(Task.CompletedTask);

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                backupProcess.Object,
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            await coordinator.RestoreBackupAsync(restoreRun, CancellationToken.None);

            Assert.Null(currentMarker);
            Assert.NotEqual(originalSecurityStamp, securityStampAtMarkerClear);
            Assert.Equal("completed", runStatusAtMarkerClear);
            Assert.Null(pendingInvalidationAtMarkerClear);
            await using (var scope = serviceProvider.CreateAsyncScope())
            {
                var invalidatedSecurityStamp = await scope.ServiceProvider
                    .GetRequiredService<UserDataContext>()
                    .Users.Where(user => user.Id == sessionUserId)
                    .Select(user => user.SecurityStamp)
                    .SingleAsync();
                Assert.NotEqual(originalSecurityStamp, invalidatedSecurityStamp);
                Assert.Equal(securityStampAtMarkerClear, invalidatedSecurityStamp);
            }

            // Only the target is restored; a rollback would restore the safety backup as well.
            backupProcess.Verify(
                process =>
                    process.RestoreBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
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

    [Fact]
    public async Task RecoverInterruptedRestoreAsync_ClearsAppliedStampBeforeRestoringSafetyBackup()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            var restoreRunId = Guid.NewGuid();
            var safetyBackupId = Guid.NewGuid();
            const string safetyContents = "safety backup";
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(
                Path.Combine(directory, $"{safetyBackupId:N}.dump"),
                safetyContents
            );
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = safetyBackupId,
                            Operation = "backup",
                            Status = "completed",
                            ArtifactFileName = $"{safetyBackupId:N}.dump",
                            Sha256 = Convert.ToHexString(
                                SHA256.HashData(Encoding.UTF8.GetBytes(safetyContents))
                            ),
                        }
                    );
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = restoreRunId,
                            Operation = "restore",
                            Status = "running",
                            RestoreTargetAppliedAt = DateTimeOffset.UtcNow,
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            var marker = new DatabaseBackupMaintenanceMarker(
                restoreRunId,
                safetyBackupId,
                DateTimeOffset.UtcNow
            );
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator => coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(marker);
            operationCoordinator.SetupGet(item => item.MaintenanceMarkerExists).Returns(true);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns((CancellationToken _) => Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable()));

            // Simulates a crash while the safety backup is being restored; the stamp must already be gone.
            var stampedDuringSafetyRestore = true;
            var backupProcess = new Mock<IPostgresBackupProcess>();
            backupProcess
                .Setup(process => process.RestoreBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(async (string _, CancellationToken _) =>
                {
                    var run = (await catalogStore.ReadAsync(CancellationToken.None)).Runs.Single(item =>
                        item.Id == restoreRunId
                    );
                    stampedDuringSafetyRestore = run.RestoreTargetAppliedAt is not null;
                    throw new IOException("Simulated safety restore failure");
                });

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                backupProcess.Object,
                Mock.Of<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            await coordinator.RecoverInterruptedRestoreAsync(CancellationToken.None);

            Assert.False(stampedDuringSafetyRestore);
            var storedRestoreRun = (
                await catalogStore.ReadAsync(CancellationToken.None)
            ).Runs.Single(run => run.Id == restoreRunId);
            Assert.Equal("recovery_required", storedRestoreRun.Status);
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
    public async Task RecoverInterruptedRestoreAsync_WhenSessionInvalidationFails_KeepsMarkerUntilRetryCompletes()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        await using var sqliteConnection = new SqliteConnection("Data Source=:memory:");
        await sqliteConnection.OpenAsync();

        try
        {
            await MarkAllMigrationsAppliedAsync(sqliteConnection);

            var restoreRunId = Guid.NewGuid();
            var safetyBackupId = Guid.NewGuid();
            const string safetyContents = "safety backup";
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(
                Path.Combine(directory, $"{safetyBackupId:N}.dump"),
                safetyContents
            );
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = safetyBackupId,
                            Operation = "backup",
                            Status = "completed",
                            ArtifactFileName = $"{safetyBackupId:N}.dump",
                            Sha256 = Convert.ToHexString(
                                SHA256.HashData(Encoding.UTF8.GetBytes(safetyContents))
                            ),
                        }
                    );
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = restoreRunId,
                            Operation = "restore",
                            Status = "running",
                            RestoreTargetAppliedAt = DateTimeOffset.UtcNow,
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            DatabaseBackupMaintenanceMarker? currentMarker = new DatabaseBackupMaintenanceMarker(
                restoreRunId,
                safetyBackupId,
                DateTimeOffset.UtcNow
            );
            var clearAttempts = 0;
            var invalidationAttempts = 0;
            var invalidationAttemptsAtMarkerClear = 0;
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .ReturnsAsync(() => currentMarker);
            operationCoordinator
                .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
                .Returns(() => currentMarker is not null);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                        Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable())
                );
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveLongRunningOperationLockAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                        Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable())
                );
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ClearMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .Returns(() =>
                {
                    clearAttempts++;
                    invalidationAttemptsAtMarkerClear = invalidationAttempts;
                    currentMarker = null;
                    return Task.CompletedTask;
                });

            var backupProcess = new Mock<IPostgresBackupProcess>();
            backupProcess
                .Setup(process =>
                    process.RestoreBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
                )
                .Returns(Task.CompletedTask);

            var services = new ServiceCollection();
            services.AddDbContext<UserDataContext>(options =>
                options
                    .UseSqlite(sqliteConnection)
                    // The SQLite test model differs from the Npgsql migration snapshot; the
                    // migration history is seeded above, so the recovery's migrate step is a no-op.
                    .ConfigureWarnings(warnings =>
                        warnings.Ignore(RelationalEventId.PendingModelChangesWarning)
                    )
            );
            services.AddScoped<DatabaseRestoreSessionInvalidator>(provider =>
            {
                if (++invalidationAttempts == 1)
                {
                    throw new InvalidOperationException(
                        "Simulated session invalidation failure"
                    );
                }

                return new DatabaseRestoreSessionInvalidator(
                    provider.GetRequiredService<UserDataContext>()
                );
            });
            using var serviceProvider = services.BuildServiceProvider();

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                backupProcess.Object,
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            await coordinator.RecoverInterruptedRestoreAsync(CancellationToken.None);

            Assert.NotNull(currentMarker);
            Assert.Equal(0, clearAttempts);
            Assert.Equal(1, invalidationAttempts);
            var pendingRestoreRun = (
                await catalogStore.ReadAsync(CancellationToken.None)
            ).Runs.Single(run => run.Id == restoreRunId);
            Assert.Equal("recovery_required", pendingRestoreRun.Status);
            Assert.Equal("restore_recovery_required", pendingRestoreRun.FailureCode);
            Assert.NotNull(pendingRestoreRun.SessionInvalidationPendingAt);

            await coordinator.ReconcileInterruptedOperationsAsync(CancellationToken.None);

            Assert.Null(currentMarker);
            Assert.Equal(1, clearAttempts);
            Assert.Equal(2, invalidationAttempts);
            Assert.Equal(2, invalidationAttemptsAtMarkerClear);
            var storedRestoreRun = (
                await catalogStore.ReadAsync(CancellationToken.None)
            ).Runs.Single(run => run.Id == restoreRunId);
            Assert.Equal("failed", storedRestoreRun.Status);
            Assert.Equal("restore_interrupted_recovered", storedRestoreRun.FailureCode);
            Assert.Null(storedRestoreRun.SessionInvalidationPendingAt);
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
    public async Task ReconcileInterruptedOperationsAsync_CompletesAppliedRestoreAndInterruptsUnappliedRestore()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        await using var sqliteConnection = new SqliteConnection("Data Source=:memory:");
        await sqliteConnection.OpenAsync();

        try
        {
            await MarkAllMigrationsAppliedAsync(sqliteConnection);

            var appliedRestoreId = Guid.NewGuid();
            var unappliedRestoreId = Guid.NewGuid();
            Directory.CreateDirectory(directory);
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = appliedRestoreId,
                            Operation = "restore",
                            Status = "running",
                            RestoreTargetAppliedAt = DateTimeOffset.UtcNow,
                        }
                    );
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = unappliedRestoreId,
                            Operation = "restore",
                            Status = "running",
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns((CancellationToken _) => Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable()));

            var services = new ServiceCollection();
            services.AddDbContext<UserDataContext>(options =>
                options
                    .UseSqlite(sqliteConnection)
                    .ConfigureWarnings(warnings =>
                        warnings.Ignore(RelationalEventId.PendingModelChangesWarning)
                    )
            );
            services.AddScoped<DatabaseRestoreSessionInvalidator>();
            using var serviceProvider = services.BuildServiceProvider();

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                Mock.Of<IPostgresBackupProcess>(),
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            await coordinator.ReconcileInterruptedOperationsAsync(CancellationToken.None);

            var runs = (await catalogStore.ReadAsync(CancellationToken.None)).Runs;
            var appliedRun = runs.Single(run => run.Id == appliedRestoreId);
            Assert.Equal("completed", appliedRun.Status);
            var unappliedRun = runs.Single(run => run.Id == unappliedRestoreId);
            Assert.Equal("failed", unappliedRun.Status);
            Assert.Equal("operation_interrupted", unappliedRun.FailureCode);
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
    public async Task ReconcileInterruptedOperationsAsync_FinalizesRecoveryRequiredRunWhenMarkerIsMissing()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            var recoveryRunId = Guid.NewGuid();
            Directory.CreateDirectory(directory);
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = recoveryRunId,
                            Operation = "restore",
                            Status = "recovery_required",
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                        Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable())
                );

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                Mock.Of<IPostgresBackupProcess>(),
                Mock.Of<IServiceScopeFactory>(),
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            await coordinator.ReconcileInterruptedOperationsAsync(CancellationToken.None);

            var recoveryRun = (await catalogStore.ReadAsync(CancellationToken.None)).Runs.Single(
                run => run.Id == recoveryRunId
            );
            Assert.Equal("failed", recoveryRun.Status);
            Assert.Equal("restore_interrupted_recovered", recoveryRun.FailureCode);
            Assert.NotNull(recoveryRun.CompletedAt);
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
    public async Task ReconcileInterruptedOperationsAsync_DispatchesFailureAfterReleasingOperationLock()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            Directory.CreateDirectory(directory);
            var runId = Guid.NewGuid();
            var catalogStore = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions { DirectoryPath = directory }
            );
            await catalogStore.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = runId,
                            Operation = "backup",
                            Status = "running",
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            var lockReleased = false;
            var operationCoordinator = new Mock<IDatabaseOperationCoordinator>();
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.ReadMaintenanceMarkerAsync(It.IsAny<CancellationToken>())
                )
                .ReturnsAsync((DatabaseBackupMaintenanceMarker?)null);
            operationCoordinator
                .SetupGet(coordinator => coordinator.MaintenanceMarkerExists)
                .Returns(false);
            operationCoordinator
                .Setup(coordinator =>
                    coordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (CancellationToken _) =>
                        Task.FromResult<IAsyncDisposable>(
                            new CallbackAsyncDisposable(() => lockReleased = true)
                        )
                );

            var dispatchStartedAfterLockRelease = false;
            var serviceScopeFactory = new Mock<IServiceScopeFactory>();
            serviceScopeFactory
                .Setup(factory => factory.CreateScope())
                .Callback(() => dispatchStartedAfterLockRelease = lockReleased)
                .Throws<InvalidOperationException>();

            var coordinator = new DatabaseBackupCoordinator(
                catalogStore,
                operationCoordinator.Object,
                Mock.Of<IPostgresBackupProcess>(),
                serviceScopeFactory.Object,
                Mock.Of<IStringLocalizer<ApiResponseStrings>>(),
                NullLogger<DatabaseBackupCoordinator>.Instance
            );

            await coordinator.ReconcileInterruptedOperationsAsync(CancellationToken.None);

            Assert.True(dispatchStartedAfterLockRelease);
            Assert.True(lockReleased);
            var failedRun = (await catalogStore.ReadAsync(CancellationToken.None)).Runs.Single();
            Assert.Equal("failed", failedRun.Status);
            Assert.Equal("operation_interrupted", failedRun.FailureCode);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static async Task MarkAllMigrationsAppliedAsync(SqliteConnection sqliteConnection)
    {
        var dbOptions = new DbContextOptionsBuilder<UserDataContext>()
            .UseSqlite(sqliteConnection)
            .Options;
        await using var setupContext = new UserDataContext(dbOptions);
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

    private sealed class NoopAsyncDisposable : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CallbackAsyncDisposable(Action onDispose) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            onDispose();
            return ValueTask.CompletedTask;
        }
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
