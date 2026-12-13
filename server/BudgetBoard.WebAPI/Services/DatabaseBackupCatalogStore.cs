using System.Text.Json;
using System.Text.Json.Serialization;
using BudgetBoard.WebAPI.Models;

namespace BudgetBoard.WebAPI.Services;

public sealed class DatabaseBackupCatalogStore(DatabaseBackupOptions options)
{
    private const int CurrentCatalogVersion = 1;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = true,
    };

    private readonly string _catalogPath = Path.Combine(options.DirectoryPath, "catalog.json");
    private readonly string _catalogLockPath = Path.Combine(options.DirectoryPath, "catalog.lock");
    private readonly string _maintenancePath = Path.Combine(
        options.DirectoryPath,
        "maintenance.json"
    );
    private readonly SemaphoreSlim _processLock = new(1, 1);

    public string DirectoryPath { get; } = options.DirectoryPath;

    public bool MaintenanceMarkerExists => File.Exists(_maintenancePath);

    public async Task<DatabaseBackupCatalog> ReadAsync(CancellationToken cancellationToken)
    {
        await using var catalogLock = await AcquireLockLeaseAsync(cancellationToken);
        return await ReadUnlockedAsync(cancellationToken);
    }

    public async Task<TResult> UpdateAsync<TResult>(
        Func<DatabaseBackupCatalog, TResult> update,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(update);
        await using var catalogLock = await AcquireLockLeaseAsync(cancellationToken);
        var catalog = await ReadUnlockedAsync(cancellationToken);
        var result = update(catalog);
        catalog.UpdatedAt = DateTimeOffset.UtcNow;
        await WriteUnlockedAsync(catalog, cancellationToken);
        return result;
    }

    public async Task<bool> UpdateIfChangedAsync(
        Func<DatabaseBackupCatalog, bool> updateIfChanged,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(updateIfChanged);
        await using var catalogLock = await AcquireLockLeaseAsync(cancellationToken);
        var catalog = await ReadUnlockedAsync(cancellationToken);
        if (!updateIfChanged(catalog))
        {
            return false;
        }

        catalog.UpdatedAt = DateTimeOffset.UtcNow;
        await WriteUnlockedAsync(catalog, cancellationToken);
        return true;
    }

    public async Task<int> DeleteOrphanedBackupArtifactsAsync(
        CancellationToken cancellationToken
    )
    {
        await using var catalogLock = await AcquireLockLeaseAsync(cancellationToken);
        var catalog = await ReadUnlockedAsync(cancellationToken);
        var referencedArtifacts = catalog
            .Runs.Where(run =>
                string.Equals(
                    run.ArtifactFileName,
                    $"{run.Id:N}.dump",
                    StringComparison.Ordinal
                )
            )
            .Select(run => run.ArtifactFileName!)
            .ToHashSet(StringComparer.Ordinal);

        var deletedCount = 0;
        foreach (var path in Directory.EnumerateFiles(DirectoryPath))
        {
            var fileName = Path.GetFileName(path);
            var extension = Path.GetExtension(fileName);
            var runIdText = Path.GetFileNameWithoutExtension(fileName);
            if (
                extension is not (".dump" or ".tmp")
                || !Guid.TryParseExact(runIdText, "N", out var runId)
                || !string.Equals(runIdText, runId.ToString("N"), StringComparison.Ordinal)
            )
            {
                continue;
            }

            if (extension == ".dump" && referencedArtifacts.Contains(fileName))
            {
                continue;
            }

            File.Delete(path);
            deletedCount++;
        }

        return deletedCount;
    }

    public async Task WriteMaintenanceMarkerAsync(
        DatabaseBackupMaintenanceMarker marker,
        CancellationToken cancellationToken
    )
    {
        await using var catalogLock = await AcquireLockLeaseAsync(cancellationToken);
        var temporaryPath = Path.Combine(
            DirectoryPath,
            $"maintenance.{Guid.NewGuid():N}.tmp"
        );
        try
        {
            await using (var stream = CreateSecureFile(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(stream, marker, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, _maintenancePath, overwrite: true);
        }
        finally
        {
            DeleteTemporaryFile(temporaryPath);
        }
    }

    public async Task ClearMaintenanceMarkerAsync(CancellationToken cancellationToken)
    {
        await using var catalogLock = await AcquireLockLeaseAsync(cancellationToken);
        if (File.Exists(_maintenancePath))
        {
            File.Delete(_maintenancePath);
        }
    }

    public async Task<DatabaseBackupMaintenanceMarker?> ReadMaintenanceMarkerAsync(
        CancellationToken cancellationToken
    )
    {
        if (!File.Exists(_maintenancePath))
        {
            return null;
        }

        await using var stream = File.OpenRead(_maintenancePath);
        return await JsonSerializer.DeserializeAsync<DatabaseBackupMaintenanceMarker>(
            stream,
            JsonOptions,
            cancellationToken
        );
    }

    public async Task<(bool Available, string? ErrorCode, long? FreeSpaceBytes)> CheckStorageAsync(
        CancellationToken cancellationToken
    )
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(DirectoryPath);
            var probePath = Path.Combine(DirectoryPath, $"probe.{Guid.NewGuid():N}");
            await using (CreateSecureFile(probePath))
            {
                await Task.CompletedTask;
            }
            File.Delete(probePath);

            var root = Path.GetPathRoot(Path.GetFullPath(DirectoryPath));
            long? freeSpace = root is null ? null : new DriveInfo(root).AvailableFreeSpace;
            return (true, null, freeSpace);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            return (false, "storage_permission_denied", null);
        }
        catch (IOException)
        {
            return (false, "storage_unavailable", null);
        }
        catch (ArgumentException)
        {
            return (false, "storage_unavailable", null);
        }
    }

    private async Task<DatabaseBackupCatalog> ReadUnlockedAsync(
        CancellationToken cancellationToken
    )
    {
        Directory.CreateDirectory(DirectoryPath);
        if (!File.Exists(_catalogPath))
        {
            return new DatabaseBackupCatalog { Version = CurrentCatalogVersion };
        }

        await using var stream = File.OpenRead(_catalogPath);
        var catalog = await JsonSerializer.DeserializeAsync<DatabaseBackupCatalog>(
            stream,
            JsonOptions,
            cancellationToken
        );
        if (catalog is null || catalog.Version != CurrentCatalogVersion)
        {
            throw new InvalidDataException("The backup catalog version is not supported.");
        }

        catalog.Settings ??= new DatabaseBackupSettingsData();
        catalog.Runs ??= [];
        return catalog;
    }

    private async Task WriteUnlockedAsync(
        DatabaseBackupCatalog catalog,
        CancellationToken cancellationToken
    )
    {
        Directory.CreateDirectory(DirectoryPath);
        var temporaryPath = Path.Combine(DirectoryPath, $"catalog.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = CreateSecureFile(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(stream, catalog, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, _catalogPath, overwrite: true);
        }
        finally
        {
            DeleteTemporaryFile(temporaryPath);
        }
    }

    private FileStream CreateLockFile()
    {
        var streamOptions = new FileStreamOptions
        {
            Mode = FileMode.OpenOrCreate,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous,
        };
        SetSecureCreateMode(streamOptions);
        return new FileStream(_catalogLockPath, streamOptions);
    }

    private static FileStream CreateSecureFile(string path)
    {
        var streamOptions = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous,
        };
        SetSecureCreateMode(streamOptions);
        return new FileStream(path, streamOptions);
    }

    private static void SetSecureCreateMode(FileStreamOptions options)
    {
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }
    }

    private void DeleteTemporaryFile(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private sealed class CatalogLock(DatabaseBackupCatalogStore store, FileStream stream)
        : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await stream.DisposeAsync();
            store._processLock.Release();
        }
    }

    private async Task<IAsyncDisposable> AcquireLockLeaseAsync(
        CancellationToken cancellationToken
    )
    {
        var stream = await AcquireLockFileAsync(cancellationToken);
        return new CatalogLock(this, stream);
    }

    private async Task<FileStream> AcquireLockFileAsync(CancellationToken cancellationToken)
    {
        await _processLock.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return CreateLockFile();
                }
                catch (IOException)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
                }
            }
        }
        catch
        {
            _processLock.Release();
            throw;
        }
    }
}

public sealed class DatabaseBackupCatalog
{
    public int Version { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DatabaseBackupSettingsData Settings { get; set; } = new();
    public List<DatabaseBackupRunData> Runs { get; set; } = [];
}

public sealed class DatabaseBackupSettingsData
{
    public bool ScheduleEnabled { get; set; }
    public string Frequency { get; set; } = "daily";
    public DayOfWeek? DayOfWeek { get; set; }
    public string ScheduledTime { get; set; } = "02:00";
    public int RetentionCount { get; set; } = 5;
    public DateTimeOffset? NextScheduledAt { get; set; }
}

public sealed class DatabaseBackupRunData
{
    public Guid Id { get; set; }
    public Guid? TargetBackupId { get; set; }
    public Guid? RequestedBy { get; set; }
    public string Operation { get; set; } = "backup";
    public string Trigger { get; set; } = "manual";
    public string Status { get; set; } = "queued";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ArtifactFileName { get; set; }
    public string? Sha256 { get; set; }
    public long? SizeBytes { get; set; }
    public string[] AppliedMigrations { get; set; } = [];
    public string? FailureCode { get; set; }
    public string? FailureMessage { get; set; }
}

public sealed record DatabaseBackupMaintenanceMarker(
    Guid RestoreRunId,
    Guid SafetyBackupId,
    DateTimeOffset StartedAt
);
