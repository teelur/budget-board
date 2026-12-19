using BudgetBoard.WebAPI.Services;
using FluentAssertions;

namespace BudgetBoard.IntegrationTests;

public class DatabaseBackupCatalogStoreTests
{
    [Fact]
    public async Task UpdateAsync_PersistsBackupSettingsAndRestrictsCatalogPermissions()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            var store = CreateStore(directory);
            await store.UpdateAsync(
                catalog =>
                {
                    catalog.Settings.ScheduleEnabled = true;
                    catalog.Settings.Frequency = "weekly";
                    catalog.Settings.DayOfWeek = DayOfWeek.Friday;
                    catalog.Settings.ScheduledTime = "03:30";
                    catalog.Settings.RetentionCount = 7;
                    return true;
                },
                CancellationToken.None
            );

            var reopenedCatalog = await CreateStore(directory).ReadAsync(CancellationToken.None);

            reopenedCatalog.Settings.ScheduleEnabled.Should().BeTrue();
            reopenedCatalog.Settings.Frequency.Should().Be("weekly");
            reopenedCatalog.Settings.DayOfWeek.Should().Be(DayOfWeek.Friday);
            reopenedCatalog.Settings.ScheduledTime.Should().Be("03:30");
            reopenedCatalog.Settings.RetentionCount.Should().Be(7);

            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                File.GetUnixFileMode(Path.Combine(directory, "catalog.json"))
                    .Should()
                    .Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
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
    public async Task UpdateIfChangedAsync_WhenNoChangeIsReported_DoesNotRewriteCatalog()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            var store = CreateStore(directory);
            await store.UpdateAsync(_ => true, CancellationToken.None);
            var catalogPath = Path.Combine(directory, "catalog.json");
            File.SetLastWriteTimeUtc(catalogPath, DateTime.UtcNow.AddHours(-1));
            var previousWriteTime = File.GetLastWriteTimeUtc(catalogPath);

            var changed = await store.UpdateIfChangedAsync(
                _ => false,
                CancellationToken.None
            );

            changed.Should().BeFalse();
            File.GetLastWriteTimeUtc(catalogPath).Should().Be(previousWriteTime);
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
    public async Task UpdateIfChangedAsync_WhenChangeIsReported_PersistsCatalog()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            var store = CreateStore(directory);
            var changed = await store.UpdateIfChangedAsync(
                catalog =>
                {
                    catalog.Settings.ScheduleEnabled = true;
                    return true;
                },
                CancellationToken.None
            );

            changed.Should().BeTrue();
            var reopenedCatalog = await CreateStore(directory).ReadAsync(CancellationToken.None);
            reopenedCatalog.Settings.ScheduleEnabled.Should().BeTrue();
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
    public async Task DeleteOrphanedBackupArtifactsAsync_RemovesOnlyUnreferencedRunArtifacts()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            var store = CreateStore(directory);
            await store.ReadAsync(CancellationToken.None);
            var referencedRunId = Guid.NewGuid();
            var orphanedDumpRunId = Guid.NewGuid();
            var orphanedTemporaryRunId = Guid.NewGuid();
            var referencedDumpPath = Path.Combine(directory, $"{referencedRunId:N}.dump");
            var orphanedDumpPath = Path.Combine(directory, $"{orphanedDumpRunId:N}.dump");
            var orphanedTemporaryPath = Path.Combine(directory, $"{orphanedTemporaryRunId:N}.tmp");
            var catalogTemporaryPath = Path.Combine(directory, $"catalog.{Guid.NewGuid():N}.tmp");

            await File.WriteAllTextAsync(referencedDumpPath, "referenced");
            await File.WriteAllTextAsync(orphanedDumpPath, "orphan");
            await File.WriteAllTextAsync(orphanedTemporaryPath, "partial");
            await File.WriteAllTextAsync(catalogTemporaryPath, "catalog temp");
            await store.UpdateAsync(
                catalog =>
                {
                    catalog.Runs.Add(
                        new DatabaseBackupRunData
                        {
                            Id = referencedRunId,
                            ArtifactFileName = $"{referencedRunId:N}.dump",
                        }
                    );
                    return true;
                },
                CancellationToken.None
            );

            var deletedCount = await store.DeleteOrphanedBackupArtifactsAsync(
                CancellationToken.None
            );

            deletedCount.Should().Be(2);
            File.Exists(referencedDumpPath).Should().BeTrue();
            File.Exists(orphanedDumpPath).Should().BeFalse();
            File.Exists(orphanedTemporaryPath).Should().BeFalse();
            File.Exists(catalogTemporaryPath).Should().BeTrue();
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
    public async Task ReadAsync_WhenCatalogLockRemainsHeld_ThrowsAfterConfiguredTimeout()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            Directory.CreateDirectory(directory);
            var lockPath = Path.Combine(directory, "catalog.lock");
            using var heldLock = new FileStream(
                lockPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None
            );
            var store = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions
                {
                    DirectoryPath = directory,
                    CatalogLockTimeout = TimeSpan.FromMilliseconds(150),
                }
            );
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));

            var exception = await Assert.ThrowsAsync<IOException>(async () =>
                await store.ReadAsync(timeout.Token)
            );

            exception.Message.Should().Contain("Timed out");
            heldLock.Dispose();
            (await store.ReadAsync(CancellationToken.None)).Should().NotBeNull();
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
    public async Task ReadAsync_WhenCatalogLockIsReleased_CompletesWaitingRead()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            Directory.CreateDirectory(directory);
            var lockPath = Path.Combine(directory, "catalog.lock");
            using var heldLock = new FileStream(
                lockPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None
            );
            var store = new DatabaseBackupCatalogStore(
                new DatabaseBackupOptions
                {
                    DirectoryPath = directory,
                    CatalogLockTimeout = TimeSpan.FromSeconds(2),
                }
            );

            var read = store.ReadAsync(CancellationToken.None);
            await Task.Delay(TimeSpan.FromMilliseconds(100));
            heldLock.Dispose();

            (await read.WaitAsync(TimeSpan.FromSeconds(2))).Should().NotBeNull();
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
    public void FindVolumeRootForPath_UsesMostSpecificContainingMount()
    {
        var mount = Path.Combine(Path.GetTempPath(), "budget-board-nas");
        var path = Path.Combine(mount, "backups");
        var root = Path.GetPathRoot(path)!;

        var volumeRoot = DatabaseBackupCatalogStore.FindVolumeRootForPath(
            path,
            [root, mount]
        );

        volumeRoot.Should().Be(Path.GetFullPath(mount));
    }

    [Fact]
    public void FindVolumeRootForPath_DoesNotMatchSiblingMountPrefix()
    {
        var mount = Path.Combine(Path.GetTempPath(), "budget-board-nas");
        var siblingPath = Path.Combine(Path.GetTempPath(), "budget-board-nas-backups");
        var root = Path.GetPathRoot(siblingPath)!;

        var volumeRoot = DatabaseBackupCatalogStore.FindVolumeRootForPath(
            siblingPath,
            [root, mount]
        );

        volumeRoot.Should().Be(Path.GetFullPath(root));
    }

    [Fact]
    public void MaintenanceMarkerExists_WhenMarkerPathIsDirectory_FailsClosed()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );

        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "maintenance.json"));
            var store = CreateStore(directory);

            store.MaintenanceMarkerExists.Should().BeTrue();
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
    public void MaintenanceMarkerExists_WhenMarkerIsMissing_ReturnsFalse()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        var store = CreateStore(directory);

        store.MaintenanceMarkerExists.Should().BeFalse();
    }

    [Fact]
    public void MaintenanceMarkerExists_WhenBackupDirectoryIsInaccessible_ThrowsUnauthorizedAccessException()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        var directory = Path.Combine(
            Path.GetTempPath(),
            $"budget-board-backups-{Guid.NewGuid():N}"
        );
        Directory.CreateDirectory(directory);
        var originalMode = File.GetUnixFileMode(directory);

        try
        {
            File.SetUnixFileMode(directory, UnixFileMode.None);
            var store = CreateStore(directory);

            Action readMarker = () => _ = store.MaintenanceMarkerExists;
            readMarker.Should().Throw<UnauthorizedAccessException>();
        }
        finally
        {
            File.SetUnixFileMode(directory, originalMode);
            Directory.Delete(directory, recursive: true);
        }
    }

    private static DatabaseBackupCatalogStore CreateStore(string directory) =>
        new(new DatabaseBackupOptions { DirectoryPath = directory });
}
