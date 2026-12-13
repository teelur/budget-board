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

    private static DatabaseBackupCatalogStore CreateStore(string directory) =>
        new(new DatabaseBackupOptions { DirectoryPath = directory });
}
