using System.Security.Cryptography;
using System.Text.Json;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Npgsql;

namespace BudgetBoard.WebAPI.Services;

public sealed class DatabaseBackupCoordinator(
    DatabaseBackupCatalogStore catalogStore,
    IDatabaseOperationCoordinator operationCoordinator,
    IPostgresBackupProcess backupProcess,
    IServiceScopeFactory serviceScopeFactory,
    IStringLocalizer<ApiResponseStrings> responseLocalizer,
    ILogger<DatabaseBackupCoordinator> logger
) : BackgroundService, IDatabaseBackupService
{
    private static readonly TimeSpan WorkerDelay = TimeSpan.FromSeconds(2);
    private readonly SemaphoreSlim _restoreRecoveryGate = new(1, 1);

    public async Task<DatabaseBackupsResponse> ReadAsync(CancellationToken cancellationToken)
    {
        var storage = await catalogStore.CheckStorageAsync(cancellationToken);
        if (!storage.Available)
        {
            return new DatabaseBackupsResponse(
                ToResponse(new DatabaseBackupSettingsData()),
                false,
                storage.ErrorCode,
                null,
                false,
                GetMaintenanceMarkerStateForResponse(),
                []
            );
        }

        DatabaseBackupCatalog catalog;
        try
        {
            catalog = await catalogStore.ReadAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            logger.LogError(
                "Unable to read database backup catalog ({ExceptionType})",
                exception.GetType().Name
            );
            return new DatabaseBackupsResponse(
                ToResponse(new DatabaseBackupSettingsData()),
                false,
                "catalog_unavailable",
                storage.FreeSpaceBytes,
                false,
                GetMaintenanceMarkerStateForResponse(),
                []
            );
        }

        var availableMigrations = await GetAvailableMigrationsAsync();
        var runs = catalog.Runs
            .OrderByDescending(run => run.CreatedAt)
            .Select(run => ToResponse(run, availableMigrations))
            .ToArray();
        return new DatabaseBackupsResponse(
            ToResponse(catalog.Settings),
            true,
            null,
            storage.FreeSpaceBytes,
            catalog.Runs.Any(IsActive),
            GetMaintenanceMarkerStateForResponse(),
            runs
        );
    }

    public async Task<DatabaseBackupSettingsResponse> UpdateSettingsAsync(
        DatabaseBackupSettingsRequest request,
        CancellationToken cancellationToken
    )
    {
        await EnsureStorageAvailableAsync(cancellationToken);
        var frequency = request.Frequency.Trim().ToLowerInvariant();
        if (frequency is not ("daily" or "weekly"))
        {
            throw new DatabaseBackupServiceException("invalid_frequency", StatusCodes.Status400BadRequest);
        }

        DayOfWeek? dayOfWeek = null;
        if (frequency == "weekly")
        {
            if (
                request.DayOfWeek is null
                || !Enum.TryParse<DayOfWeek>(
                    request.DayOfWeek,
                    ignoreCase: true,
                    out var parsedDay
                )
            )
            {
                throw new DatabaseBackupServiceException("invalid_day_of_week", StatusCodes.Status400BadRequest);
            }

            dayOfWeek = parsedDay;
        }

        if (
            !TimeOnly.TryParseExact(
                request.ScheduledTime,
                "HH:mm",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out var scheduledTime
            )
        )
        {
            throw new DatabaseBackupServiceException("invalid_scheduled_time", StatusCodes.Status400BadRequest);
        }

        if (request.RetentionCount < 1)
        {
            throw new DatabaseBackupServiceException("invalid_retention_count", StatusCodes.Status400BadRequest);
        }

        var response = await catalogStore.UpdateAsync(
            catalog =>
            {
                if (catalog.Runs.Any(IsActive))
                {
                    throw new DatabaseBackupServiceException(
                        "operation_in_progress",
                        StatusCodes.Status409Conflict
                    );
                }

                catalog.Settings.ScheduleEnabled = request.ScheduleEnabled;
                catalog.Settings.Frequency = frequency;
                catalog.Settings.DayOfWeek = dayOfWeek;
                catalog.Settings.ScheduledTime = scheduledTime.ToString(
                    "HH:mm",
                    System.Globalization.CultureInfo.InvariantCulture
                );
                catalog.Settings.RetentionCount = request.RetentionCount;
                catalog.Settings.NextScheduledAt = request.ScheduleEnabled
                    ? GetNextScheduledAt(DateTimeOffset.UtcNow, catalog.Settings)
                    : null;
                return ToResponse(catalog.Settings);
            },
            cancellationToken
        );
        return response;
    }

    public async Task<DatabaseBackupOperationResponse> CreateManualBackupAsync(
        Guid actorId,
        CancellationToken cancellationToken
    )
    {
        if (operationCoordinator.MaintenanceMarkerExists)
        {
            throw new DatabaseBackupServiceException(
                "restore_recovery_required",
                StatusCodes.Status409Conflict
            );
        }

        await EnsureStorageAvailableAsync(cancellationToken);
        var run = await catalogStore.UpdateAsync(
            catalog =>
            {
                if (operationCoordinator.MaintenanceMarkerExists)
                {
                    throw new DatabaseBackupServiceException(
                        "restore_recovery_required",
                        StatusCodes.Status409Conflict
                    );
                }

                if (catalog.Runs.Any(IsActive))
                {
                    throw new DatabaseBackupServiceException(
                        "operation_in_progress",
                        StatusCodes.Status409Conflict
                    );
                }

                var newRun = NewRun("backup", "manual", actorId);
                catalog.Runs.Add(newRun);
                return newRun;
            },
            cancellationToken
        );
        return new DatabaseBackupOperationResponse(run.Id, run.Status);
    }

    public async Task<DatabaseBackupOperationResponse?> RestoreAsync(
        Guid backupId,
        Guid actorId,
        string confirmationPhrase,
        CancellationToken cancellationToken
    )
    {
        if (!string.Equals(confirmationPhrase, "RESTORE", StringComparison.Ordinal))
        {
            throw new DatabaseBackupServiceException(
                "restore_confirmation_required",
                StatusCodes.Status400BadRequest
            );
        }

        if (!await _restoreRecoveryGate.WaitAsync(0, cancellationToken))
        {
            throw new DatabaseBackupServiceException(
                "operation_in_progress",
                StatusCodes.Status409Conflict
            );
        }

        try
        {
            await EnsureStorageAvailableAsync(cancellationToken);
            var existingCatalog = await catalogStore.ReadAsync(cancellationToken);
            var maintenanceMarker = await operationCoordinator.ReadMaintenanceMarkerAsync(
                cancellationToken
            );
            var isRecovering = maintenanceMarker is not null
                && existingCatalog.Runs.Any(run => run.Status == "recovery_required");
            var availableMigrations = isRecovering
                ? await GetRecoveryAvailableMigrationsAsync(
                existingCatalog,
                maintenanceMarker!
                )
                : await GetAvailableMigrationsAsync();
            return await catalogStore.UpdateAsync(
                catalog =>
                {
                var target = catalog.Runs.SingleOrDefault(run =>
                    run.Id == backupId
                    && run.Operation == "backup"
                    && IsCompletedBackup(run)
                );
                if (target is null)
                {
                    return null;
                }

                if (!IsValidArtifactFileName(target))
                {
                    throw new DatabaseBackupServiceException(
                        "backup_unavailable",
                        StatusCodes.Status409Conflict
                    );
                }

                if (target.AppliedMigrations.Length == 0)
                {
                    throw new DatabaseBackupServiceException(
                        "backup_schema_unknown",
                        StatusCodes.Status409Conflict
                    );
                }

                if (
                    target.AppliedMigrations.Any(migration =>
                        !availableMigrations.Contains(migration, StringComparer.Ordinal)
                    )
                    )
                {
                    throw new DatabaseBackupServiceException(
                        "backup_schema_newer",
                        StatusCodes.Status409Conflict
                    );
                }

                var activeRuns = catalog.Runs.Where(IsActive).ToArray();
                var hasQueuedOrRunningRun = activeRuns.Any(run =>
                    run.Status is "queued" or "running"
                );
                var canRecover =
                    operationCoordinator.MaintenanceMarkerExists
                    && !hasQueuedOrRunningRun
                    && activeRuns.Any(run => run.Status == "recovery_required");
                if (activeRuns.Length > 0 && !canRecover)
                {
                    throw new DatabaseBackupServiceException(
                        "operation_in_progress",
                        StatusCodes.Status409Conflict
                    );
                }

                var newRun = NewRun("restore", "restore", actorId);
                newRun.TargetBackupId = backupId;
                catalog.Runs.Add(newRun);
                return new DatabaseBackupOperationResponse(newRun.Id, newRun.Status);
                },
                cancellationToken
            );
        }
        finally
        {
            _restoreRecoveryGate.Release();
        }
    }

    public async Task<bool> DeleteBackupAsync(
        Guid backupId,
        CancellationToken cancellationToken
    )
    {
        await EnsureStorageAvailableAsync(cancellationToken);
        await using var operationLockLease =
            await operationCoordinator.AcquireExclusiveLongRunningOperationLockAsync(
                cancellationToken
            );
        if (await operationCoordinator.ReadMaintenanceMarkerAsync(cancellationToken) is not null)
        {
            throw new DatabaseBackupServiceException(
                "restore_recovery_required",
                StatusCodes.Status409Conflict
            );
        }

        return await catalogStore.UpdateAsync(
            catalog =>
            {
                var backup = catalog.Runs.SingleOrDefault(run =>
                    run.Id == backupId
                    && run.Operation == "backup"
                    && IsCompletedBackup(run)
                );
                if (backup is null)
                {
                    return false;
                }

                if (
                    catalog.Runs.Any(run =>
                        run.Operation == "restore"
                        && IsActive(run)
                        && run.TargetBackupId == backupId
                    )
                )
                {
                    throw new DatabaseBackupServiceException(
                        "operation_in_progress",
                        StatusCodes.Status409Conflict
                    );
                }

                if (!IsValidArtifactFileName(backup))
                {
                    throw new DatabaseBackupServiceException(
                        "backup_unavailable",
                        StatusCodes.Status409Conflict
                    );
                }

                try
                {
                    File.Delete(GetArtifactPath(backup));
                }
                catch (UnauthorizedAccessException)
                {
                    throw new DatabaseBackupServiceException(
                        "storage_permission_denied",
                        StatusCodes.Status500InternalServerError
                    );
                }
                catch (IOException)
                {
                    throw new DatabaseBackupServiceException(
                        "storage_unavailable",
                        StatusCodes.Status500InternalServerError
                    );
                }

                backup.Status = "deleted";
                backup.ArtifactFileName = null;
                backup.Sha256 = null;
                return true;
            },
            cancellationToken
        );
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var startupRecoveryPending = true;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (startupRecoveryPending)
                {
                    await RecoverInterruptedRestoreAsync(stoppingToken);
                    await ReconcileInterruptedOperationsAsync(stoppingToken);
                    startupRecoveryPending = false;
                }

                await QueueScheduledRunIfDueAsync(stoppingToken);
                var processed = await ProcessNextQueuedRunAsync(stoppingToken);
                if (processed)
                {
                    startupRecoveryPending =
                        operationCoordinator.MaintenanceMarkerExists
                        || await HasPendingSessionInvalidationsAsync(stoppingToken);
                }

                if (!processed)
                {
                    await Task.Delay(WorkerDelay, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                if (startupRecoveryPending)
                {
                    logger.LogError(
                        exception,
                        "Database backup worker recovery failed; retrying"
                    );
                }
                else
                {
                    logger.LogError(
                        exception,
                        "Database backup worker iteration failed; recovery will be retried"
                    );
                }

                startupRecoveryPending = true;
                await Task.Delay(WorkerDelay, stoppingToken);
            }
        }
    }

    private bool GetMaintenanceMarkerStateForResponse()
    {
        try
        {
            return operationCoordinator.MaintenanceMarkerExists;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(
                "Database backup maintenance state could not be read ({ExceptionType})",
                exception.GetType().Name
            );
            return true;
        }
    }

    private async Task QueueScheduledRunIfDueAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await catalogStore.UpdateIfChangedAsync(
            catalog =>
            {
                var settings = catalog.Settings;
                if (!settings.ScheduleEnabled)
                {
                    if (settings.NextScheduledAt is null)
                    {
                        return false;
                    }

                    settings.NextScheduledAt = null;
                    return true;
                }

                if (settings.NextScheduledAt is null)
                {
                    settings.NextScheduledAt = GetNextScheduledAt(now, settings);
                    return true;
                }

                if (settings.NextScheduledAt > now || catalog.Runs.Any(IsActive))
                {
                    return false;
                }

                if (operationCoordinator.MaintenanceMarkerExists)
                {
                    return false;
                }

                catalog.Runs.Add(NewRun("backup", "scheduled", null));
                settings.NextScheduledAt = GetNextScheduledAt(now, settings);
                return true;
            },
            cancellationToken
        );
    }

    internal async Task<bool> ProcessNextQueuedRunAsync(CancellationToken cancellationToken)
    {
        var maintenanceMarkerExists = operationCoordinator.MaintenanceMarkerExists;
        var queuedRun = (await catalogStore.ReadAsync(cancellationToken)).Runs
            .Where(run => run.Status == "queued")
            .Where(run => !maintenanceMarkerExists || run.Operation != "backup")
            .OrderBy(run => run.CreatedAt)
            .FirstOrDefault();
        if (queuedRun is null)
        {
            return false;
        }

        IAsyncDisposable? operationLockLease = null;
        Guid? failureNotificationRunId = null;
        try
        {
            operationLockLease = queuedRun.Operation == "restore"
                ? await operationCoordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                    cancellationToken
                )
                : await operationCoordinator.AcquireExclusiveLongRunningOperationLockAsync(
                    cancellationToken
                );

            if (
                queuedRun.Operation == "backup"
                && operationCoordinator.MaintenanceMarkerExists
            )
            {
                return false;
            }

            var run = await catalogStore.UpdateAsync(
                catalog =>
                {
                    if (catalog.Runs.Any(existing => existing.Status == "running"))
                    {
                        return null;
                    }

                    var selected = catalog.Runs.SingleOrDefault(existing =>
                        existing.Id == queuedRun.Id && existing.Status == "queued"
                    );
                    if (selected is null)
                    {
                        return null;
                    }

                    selected.Status = "running";
                    selected.StartedAt = DateTimeOffset.UtcNow;
                    return selected;
                },
                cancellationToken
            );
            if (run is null)
            {
                return false;
            }

            var backupArtifactCompleted = false;
            try
            {
                if (run.Operation == "backup")
                {
                    await CreateBackupArtifactAsync(run, cancellationToken);
                    backupArtifactCompleted = true;
                    await ApplyRetentionAsync(run.Id, cancellationToken);
                }
                else if (run.Operation == "restore")
                {
                    await RestoreBackupAsync(run, cancellationToken);
                }
                else
                {
                    throw new InvalidDataException("Unknown database backup operation.");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (backupArtifactCompleted)
                {
                    logger.LogWarning(
                        "Database backup run {RunId} completed, but retention cleanup was interrupted",
                        run.Id
                    );
                    await MarkRetentionWarningAsync(run.Id, CancellationToken.None);
                    return true;
                }

                await MarkRunFailedAsync(
                    run.Id,
                    "operation_interrupted",
                    "failed",
                    CancellationToken.None
                );
                failureNotificationRunId = run.Id;
                return true;
            }
            catch (Exception exception)
            {
                if (backupArtifactCompleted)
                {
                    logger.LogWarning(
                        exception,
                        "Database backup run {RunId} completed, but retention cleanup failed",
                        run.Id
                    );
                    await MarkRetentionWarningAsync(run.Id, CancellationToken.None);
                    return true;
                }

                var failureCode = GetFailureCode(exception);
                logger.LogError(
                    "Database backup run {RunId} failed ({ExceptionType}, {FailureCode}); PostgreSQL SQLSTATE: {PostgresSqlState}; affected entities: {AffectedEntities}",
                    run.Id,
                    exception.GetType().Name,
                    failureCode,
                    GetPostgresSqlState(exception),
                    GetConcurrencyAffectedEntities(exception)
                );
                var failureStatus = exception is DatabaseBackupServiceException
                {
                    Code: "restore_recovery_required" or "restore_session_invalidation_required",
                }
                    ? "recovery_required"
                    : "failed";
                await MarkRunFailedAsync(
                    run.Id,
                    failureCode,
                    failureStatus,
                    CancellationToken.None
                );
                failureNotificationRunId = run.Id;
            }

            return true;
        }
        finally
        {
            if (operationLockLease is not null)
            {
                await operationLockLease.DisposeAsync();
            }

            if (failureNotificationRunId is Guid runId)
            {
                await DispatchBackupFailureAsync(runId);
            }
        }
    }

    private async Task<DatabaseBackupRunData> CreateBackupArtifactAsync(
        DatabaseBackupRunData run,
        CancellationToken cancellationToken
    )
    {
        var appliedMigrations = await GetAppliedMigrationsAsync(cancellationToken);
        var finalFileName = $"{run.Id:N}.dump";
        var finalPath = Path.Combine(catalogStore.DirectoryPath, finalFileName);
        var temporaryPath = Path.Combine(catalogStore.DirectoryPath, $"{run.Id:N}.tmp");
        var finalArtifactCreated = false;
        try
        {
            await CreateRestrictedEmptyFileAsync(temporaryPath, cancellationToken);
            await backupProcess.CreateBackupAsync(temporaryPath, cancellationToken);
            await backupProcess.ValidateBackupAsync(temporaryPath, cancellationToken);
            var fileInfo = new FileInfo(temporaryPath);
            if (!fileInfo.Exists || fileInfo.Length == 0)
            {
                throw new PostgresBackupCommandException("backup_archive_invalid");
            }

            var hash = await GetSha256Async(temporaryPath, cancellationToken);
            File.Move(temporaryPath, finalPath, overwrite: false);
            finalArtifactCreated = true;
            var completedRun = await catalogStore.UpdateAsync(
                catalog =>
                {
                    var storedRun = catalog.Runs.Single(item => item.Id == run.Id);
                    storedRun.ArtifactFileName = finalFileName;
                    storedRun.Sha256 = hash;
                    storedRun.SizeBytes = fileInfo.Length;
                    storedRun.AppliedMigrations = appliedMigrations;
                    storedRun.Status = "completed";
                    storedRun.CompletedAt = DateTimeOffset.UtcNow;
                    return storedRun;
                },
                cancellationToken
            );
            return completedRun;
        }
        catch
        {
            TryDeleteIncompleteArtifact(temporaryPath, run.Id);
            if (finalArtifactCreated)
            {
                TryDeleteIncompleteArtifact(finalPath, run.Id);
            }

            throw;
        }
    }

    internal async Task RestoreBackupAsync(
        DatabaseBackupRunData restoreRun,
        CancellationToken cancellationToken
    )
    {
        var catalog = await catalogStore.ReadAsync(cancellationToken);
        var targetBackup = catalog.Runs.SingleOrDefault(run =>
            run.Id == restoreRun.TargetBackupId
            && run.Operation == "backup"
            && IsCompletedBackup(run)
        );
        if (targetBackup is null || !IsValidArtifactFileName(targetBackup))
        {
            throw new DatabaseBackupServiceException("backup_unavailable", StatusCodes.Status409Conflict);
        }

        var targetPath = GetArtifactPath(targetBackup);
        await VerifyArtifactAsync(targetBackup, targetPath, cancellationToken);

        var existingMarker = await operationCoordinator.ReadMaintenanceMarkerAsync(
            cancellationToken
        );
        DatabaseBackupRunData safetyBackup;
        if (existingMarker is null)
        {
            safetyBackup = NewRun("backup", "pre_restore", restoreRun.RequestedBy);
            await catalogStore.UpdateAsync(
                document =>
                {
                    document.Runs.Add(safetyBackup);
                    safetyBackup.Status = "running";
                    safetyBackup.StartedAt = DateTimeOffset.UtcNow;
                    return true;
                },
                cancellationToken
            );
            try
            {
                safetyBackup = await CreateBackupArtifactAsync(safetyBackup, cancellationToken);
            }
            catch (Exception exception)
            {
                await MarkRunFailedAsync(
                    safetyBackup.Id,
                    GetFailureCode(exception),
                    "failed",
                    CancellationToken.None
                );
                throw new DatabaseBackupServiceException(
                    "safety_backup_failed",
                    StatusCodes.Status500InternalServerError
                );
            }

            existingMarker = new DatabaseBackupMaintenanceMarker(
                restoreRun.Id,
                safetyBackup.Id,
                DateTimeOffset.UtcNow
            );
            await operationCoordinator.WriteMaintenanceMarkerAsync(
                existingMarker,
                cancellationToken
            );
        }
        else
        {
            safetyBackup = catalog.Runs.SingleOrDefault(run =>
                run.Id == existingMarker.SafetyBackupId && IsCompletedBackup(run)
            ) ?? throw new DatabaseBackupServiceException(
                "safety_backup_unavailable",
                StatusCodes.Status500InternalServerError
            );
        }

        var restorePhase = "restore_backup";
        var recoverySessionInvalidationPending = false;
        try
        {
            await backupProcess.RestoreBackupAsync(targetPath, cancellationToken);
            restorePhase = "apply_migrations";
            await ApplyDatabaseMigrationsAsync(cancellationToken);
            restorePhase = "validate_database";
            await EnsureDatabaseIsUsableAsync(cancellationToken);
            restorePhase = "record_restore_target_applied";
            await MarkRestoreTargetAppliedAsync(restoreRun.Id, cancellationToken);
            restorePhase = "record_session_invalidation_pending";
            await MarkSessionInvalidationPendingAsync(
                restoreRun.Id,
                null,
                cancellationToken
            );
            recoverySessionInvalidationPending = true;
        }
        catch (Exception restoreException)
        {
            logger.LogError(
                "Database restore run {RunId} failed during {Phase} ({ExceptionType}, {FailureCode}); PostgreSQL SQLSTATE: {PostgresSqlState}; affected entities: {AffectedEntities}",
                restoreRun.Id,
                restorePhase,
                restoreException.GetType().Name,
                GetFailureCode(restoreException),
                GetPostgresSqlState(restoreException),
                GetConcurrencyAffectedEntities(restoreException)
            );

            var recoveryPhase = "clear_restore_target_applied";
            try
            {
                if (!operationCoordinator.MaintenanceMarkerExists)
                {
                    recoveryPhase = "restore_maintenance_marker";
                    await operationCoordinator.WriteMaintenanceMarkerAsync(
                        new DatabaseBackupMaintenanceMarker(
                            restoreRun.Id,
                            safetyBackup.Id,
                            DateTimeOffset.UtcNow
                        ),
                        CancellationToken.None
                    );
                }

                recoveryPhase = "clear_restore_target_applied";
                await ClearRestoreTargetAppliedAsync(restoreRun.Id, CancellationToken.None);
                recoveryPhase = "verify_safety_backup";
                var safetyPath = GetArtifactPath(safetyBackup);
                await VerifyArtifactAsync(safetyBackup, safetyPath, CancellationToken.None);
                recoveryPhase = "restore_safety_backup";
                await backupProcess.RestoreBackupAsync(safetyPath, CancellationToken.None);
                recoveryPhase = "validate_recovered_database";
                await EnsureDatabaseIsUsableAsync(CancellationToken.None);
                recoveryPhase = "record_recovered_session_invalidation_pending";
                await MarkSessionInvalidationPendingAsync(
                    restoreRun.Id,
                    "restore_failed_recovered",
                    CancellationToken.None
                );
                recoverySessionInvalidationPending = true;
                recoveryPhase = "invalidate_recovered_sessions";
                try
                {
                    await CompletePendingSessionInvalidationAsync(
                        restoreRun.Id,
                        CancellationToken.None
                    );
                }
                catch (Exception sessionInvalidationException)
                {
                    logger.LogCritical(
                        "Database restore recovery for run {RunId} committed the safety backup, but session invalidation remains pending ({ExceptionType}, {FailureCode}); PostgreSQL SQLSTATE: {PostgresSqlState}; affected entities: {AffectedEntities}",
                        restoreRun.Id,
                        sessionInvalidationException.GetType().Name,
                        GetFailureCode(sessionInvalidationException),
                        GetPostgresSqlState(sessionInvalidationException),
                        GetConcurrencyAffectedEntities(sessionInvalidationException)
                    );
                    throw new DatabaseBackupServiceException(
                        "restore_session_invalidation_required",
                        StatusCodes.Status500InternalServerError
                    );
                }

                recoveryPhase = "clear_maintenance_marker";
                try
                {
                    await operationCoordinator.ClearMaintenanceMarkerAsync(CancellationToken.None);
                }
                catch (Exception markerClearException)
                {
                    logger.LogCritical(
                        "Database restore recovery for run {RunId} completed session invalidation, but the maintenance marker could not be cleared ({ExceptionType}, {FailureCode})",
                        restoreRun.Id,
                        markerClearException.GetType().Name,
                        GetFailureCode(markerClearException)
                    );
                }

                throw new DatabaseBackupServiceException(
                    "restore_failed_recovered",
                    StatusCodes.Status500InternalServerError
                );
            }
            catch (DatabaseBackupServiceException exception)
                when (exception.Code is "restore_failed_recovered" or "restore_session_invalidation_required")
            {
                throw;
            }
            catch (Exception recoveryException)
            {
                logger.LogCritical(
                    "Database restore recovery for run {RunId} failed during {Phase} ({ExceptionType}, {FailureCode}); PostgreSQL SQLSTATE: {PostgresSqlState}; affected entities: {AffectedEntities}",
                    restoreRun.Id,
                    recoveryPhase,
                    recoveryException.GetType().Name,
                    GetFailureCode(recoveryException),
                    GetPostgresSqlState(recoveryException),
                    GetConcurrencyAffectedEntities(recoveryException)
                );
                var markerStillExists = operationCoordinator.MaintenanceMarkerExists;
                throw new DatabaseBackupServiceException(
                    markerStillExists
                        ? "restore_recovery_required"
                        : recoverySessionInvalidationPending
                            ? "restore_session_invalidation_required"
                            : "restore_failed_recovered",
                    StatusCodes.Status500InternalServerError
                );
            }
        }

        try
        {
            await CompletePendingSessionInvalidationAsync(
                restoreRun.Id,
                CancellationToken.None
            );
        }
        catch (Exception sessionInvalidationException)
        {
            logger.LogCritical(
                "Database restore run {RunId} was committed, but session invalidation remains pending ({ExceptionType}, {FailureCode}); PostgreSQL SQLSTATE: {PostgresSqlState}; affected entities: {AffectedEntities}. The worker will retry it.",
                restoreRun.Id,
                sessionInvalidationException.GetType().Name,
                GetFailureCode(sessionInvalidationException),
                GetPostgresSqlState(sessionInvalidationException),
                GetConcurrencyAffectedEntities(sessionInvalidationException)
            );
            throw new DatabaseBackupServiceException(
                "restore_session_invalidation_required",
                StatusCodes.Status500InternalServerError
            );
        }

        try
        {
            await operationCoordinator.ClearMaintenanceMarkerAsync(CancellationToken.None);
        }
        catch (Exception markerClearException)
        {
            logger.LogCritical(
                "Database restore run {RunId} completed session invalidation, but the maintenance marker could not be cleared ({ExceptionType}, {FailureCode})",
                restoreRun.Id,
                markerClearException.GetType().Name,
                GetFailureCode(markerClearException)
            );
        }

        try
        {
            var remainingMarker = await operationCoordinator.ReadMaintenanceMarkerAsync(
                CancellationToken.None
            );
            if (remainingMarker is null)
            {
                await ApplyRetentionAsync(safetyBackup.Id, cancellationToken);
            }
            else
            {
                logger.LogWarning(
                    "Database restore run {RunId} completed but backup retention was skipped because maintenance marker for run {MarkerRunId} remains",
                    restoreRun.Id,
                    remainingMarker.RestoreRunId
                );
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Database restore completed but backup retention cleanup failed ({ExceptionType})",
                exception.GetType().Name
            );
        }
    }

    internal async Task RecoverInterruptedRestoreAsync(CancellationToken cancellationToken)
    {
        await _restoreRecoveryGate.WaitAsync(cancellationToken);
        try
        {
            var marker = await operationCoordinator.ReadMaintenanceMarkerAsync(cancellationToken);
            if (marker is null)
            {
                return;
            }

            var operationLockLease =
                await operationCoordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                cancellationToken
            );
            Guid? failureNotificationRunId = null;
            try
            {
                marker = await operationCoordinator.ReadMaintenanceMarkerAsync(cancellationToken);
                if (marker is null)
                {
                    return;
                }

                var catalog = await catalogStore.ReadAsync(cancellationToken);
                var markedRestoreRun = catalog.Runs.SingleOrDefault(run =>
                    run.Id == marker.RestoreRunId && run.Operation == "restore"
                );
                if (
                    markedRestoreRun?.SessionInvalidationPendingAt is not null
                    || markedRestoreRun?.Status == "completed"
                    || markedRestoreRun is
                        {
                            Status: "failed",
                            FailureCode: "restore_failed_recovered" or "restore_interrupted_recovered",
                        }
                )
                {
                    return;
                }

                var safetyBackup = catalog.Runs.SingleOrDefault(run =>
                    run.Id == marker.SafetyBackupId && IsCompletedBackup(run)
                );
                if (safetyBackup is null)
                {
                    await MarkRunFailedAsync(
                        marker.RestoreRunId,
                        "safety_backup_unavailable",
                        "recovery_required",
                        cancellationToken
                    );
                    failureNotificationRunId = marker.RestoreRunId;
                    return;
                }

                var recoveryPhase = "clear_restore_target_applied";
                var sessionInvalidationPending = false;
                try
                {
                    await ClearRestoreTargetAppliedAsync(marker.RestoreRunId, cancellationToken);
                    recoveryPhase = "verify_safety_backup";
                    var safetyPath = GetArtifactPath(safetyBackup);
                    await VerifyArtifactAsync(safetyBackup, safetyPath, cancellationToken);
                    recoveryPhase = "restore_safety_backup";
                    await backupProcess.RestoreBackupAsync(safetyPath, cancellationToken);
                    recoveryPhase = "validate_recovered_database";
                    await EnsureDatabaseIsUsableAsync(cancellationToken);
                    recoveryPhase = "record_recovered_session_invalidation_pending";
                    await MarkSessionInvalidationPendingAsync(
                        marker.RestoreRunId,
                        "restore_interrupted_recovered",
                        cancellationToken
                    );
                    sessionInvalidationPending = true;
                    recoveryPhase = "invalidate_recovered_sessions";
                    await CompletePendingSessionInvalidationAsync(
                        marker.RestoreRunId,
                        CancellationToken.None
                    );
                    sessionInvalidationPending = false;
                    recoveryPhase = "clear_maintenance_marker";
                    try
                    {
                        await operationCoordinator.ClearMaintenanceMarkerAsync(CancellationToken.None);
                    }
                    catch (Exception markerClearException)
                    {
                        logger.LogCritical(
                            "Interrupted database restore recovery for run {RunId} completed session invalidation, but the maintenance marker could not be cleared ({ExceptionType}, {FailureCode})",
                            marker.RestoreRunId,
                            markerClearException.GetType().Name,
                            GetFailureCode(markerClearException)
                        );
                    }

                    failureNotificationRunId = marker.RestoreRunId;
                }
                catch (Exception exception)
                {
                    logger.LogCritical(
                        "Interrupted database restore recovery for run {RunId} failed during {Phase} ({ExceptionType}, {FailureCode}); PostgreSQL SQLSTATE: {PostgresSqlState}; affected entities: {AffectedEntities}",
                        marker.RestoreRunId,
                        recoveryPhase,
                        exception.GetType().Name,
                        GetFailureCode(exception),
                        GetPostgresSqlState(exception),
                        GetConcurrencyAffectedEntities(exception)
                    );
                    // Without the marker the run cannot stay recovery_required.
                    var markerStillExists = operationCoordinator.MaintenanceMarkerExists;
                    var recoveryStillRequired = markerStillExists || sessionInvalidationPending;
                    await MarkRunFailedAsync(
                        marker.RestoreRunId,
                        markerStillExists
                            ? "restore_recovery_required"
                            : sessionInvalidationPending
                                ? "restore_session_invalidation_required"
                                : "restore_interrupted_recovered",
                        recoveryStillRequired ? "recovery_required" : "failed",
                        CancellationToken.None
                    );
                    failureNotificationRunId = marker.RestoreRunId;
                }
            }
            finally
            {
                await operationLockLease.DisposeAsync();
                if (failureNotificationRunId is Guid runId)
                {
                    await DispatchBackupFailureAsync(runId);
                }
            }
        }
        finally
        {
            _restoreRecoveryGate.Release();
        }
    }

    internal async Task ReconcileInterruptedOperationsAsync(
        CancellationToken cancellationToken
    )
    {
        var operationLockLease =
            await operationCoordinator.AcquireExclusiveDatabaseOperationLocksAsync(
                cancellationToken
            );
        var failureNotificationRunIds = new List<Guid>();
        try
        {
            var maintenanceMarker = await operationCoordinator.ReadMaintenanceMarkerAsync(
                cancellationToken
            );
            if (maintenanceMarker is not null)
            {
                var markedRestoreRun = (await catalogStore.ReadAsync(cancellationToken)).Runs
                    .SingleOrDefault(run =>
                        run.Id == maintenanceMarker.RestoreRunId && run.Operation == "restore"
                    );
                if (markedRestoreRun?.SessionInvalidationPendingAt is not null)
                {
                    var failureCode = markedRestoreRun.SessionInvalidationFailureCode;
                    await CompletePendingSessionInvalidationAsync(
                        markedRestoreRun.Id,
                        cancellationToken
                    );
                    if (failureCode is not null)
                    {
                        failureNotificationRunIds.Add(markedRestoreRun.Id);
                    }

                    await operationCoordinator.ClearMaintenanceMarkerAsync(cancellationToken);
                }
                else if (
                    markedRestoreRun?.Status == "completed"
                    || markedRestoreRun is
                        {
                            Status: "failed",
                            FailureCode: "restore_failed_recovered"
                                or "restore_interrupted_recovered",
                        }
                )
                {
                    await operationCoordinator.ClearMaintenanceMarkerAsync(cancellationToken);
                }

                return;
            }

            await CompleteRestoresWithAppliedTargetAsync(cancellationToken);
            await CompletePendingSessionInvalidationsAsync(
                cancellationToken,
                failureNotificationRunIds
            );
            await MarkStaleRecoveryRequiredRunsAsync(cancellationToken);
            await MarkInterruptedRunsAsync(cancellationToken, failureNotificationRunIds);
            var deletedArtifactCount = await catalogStore.DeleteOrphanedBackupArtifactsAsync(
                cancellationToken
            );
            if (deletedArtifactCount > 0)
            {
                logger.LogInformation(
                    "Removed {ArtifactCount} orphaned database backup artifacts",
                    deletedArtifactCount
                );
            }
        }
        finally
        {
            await operationLockLease.DisposeAsync();
            foreach (var runId in failureNotificationRunIds)
            {
                await DispatchBackupFailureAsync(runId);
            }
        }
    }

    private async Task CompleteRestoresWithAppliedTargetAsync(CancellationToken cancellationToken)
    {
        var catalog = await catalogStore.ReadAsync(cancellationToken);
        var appliedRunIds = catalog
            .Runs.Where(run =>
                run.Operation == "restore"
                && run.RestoreTargetAppliedAt is not null
                && run.SessionInvalidationPendingAt is null
                && run.Status != "completed"
            )
            .Select(run => run.Id)
            .ToList();
        foreach (var runId in appliedRunIds)
        {
            logger.LogInformation(
                "Scheduling session invalidation for database restore run {RunId} that was applied before a server restart",
                runId
            );
            await MarkSessionInvalidationPendingAsync(runId, null, cancellationToken);
        }
    }

    private async Task CompletePendingSessionInvalidationsAsync(
        CancellationToken cancellationToken,
        List<Guid> failureNotificationRunIds
    )
    {
        var pendingRuns = (await catalogStore.ReadAsync(cancellationToken)).Runs
            .Where(run =>
                run.Operation == "restore" && run.SessionInvalidationPendingAt is not null
            )
            .Select(run => new { run.Id, run.SessionInvalidationFailureCode })
            .ToList();
        foreach (var run in pendingRuns)
        {
            await CompletePendingSessionInvalidationAsync(run.Id, cancellationToken);
            if (run.SessionInvalidationFailureCode is not null)
            {
                failureNotificationRunIds.Add(run.Id);
            }
        }
    }

    private async Task<bool> HasPendingSessionInvalidationsAsync(
        CancellationToken cancellationToken
    ) =>
        (await catalogStore.ReadAsync(cancellationToken)).Runs.Any(run =>
            run.Operation == "restore" && run.SessionInvalidationPendingAt is not null
        );

    private async Task MarkSessionInvalidationPendingAsync(
        Guid runId,
        string? failureCodeAfterInvalidation,
        CancellationToken cancellationToken
    )
    {
        await catalogStore.UpdateAsync(
            catalog =>
            {
                var run = catalog.Runs.Single(item => item.Id == runId);
                run.SessionInvalidationPendingAt = DateTimeOffset.UtcNow;
                run.SessionInvalidationFailureCode = failureCodeAfterInvalidation;
                run.Status = "recovery_required";
                run.CompletedAt = null;
                run.FailureCode = "restore_session_invalidation_required";
                run.FailureMessage = GetSafeFailureMessage(run.FailureCode);
                return true;
            },
            cancellationToken
        );
    }

    private async Task CompletePendingSessionInvalidationAsync(
        Guid runId,
        CancellationToken cancellationToken
    )
    {
        var run = (await catalogStore.ReadAsync(cancellationToken)).Runs.SingleOrDefault(item =>
            item.Id == runId && item.Operation == "restore"
        );
        if (run?.SessionInvalidationPendingAt is null)
        {
            return;
        }

        var failureCodeAfterInvalidation = run.SessionInvalidationFailureCode;
        if (failureCodeAfterInvalidation is null && run.RestoreTargetAppliedAt is null)
        {
            throw new InvalidDataException(
                "The pending session invalidation has no recorded restore outcome."
            );
        }

        await MarkRecoveredRestoreRunsAsync(runId, cancellationToken);
        await InvalidateUserSessionsAsync(cancellationToken);
        await catalogStore.UpdateAsync(
            catalog =>
            {
                var completedRun = catalog.Runs.Single(item => item.Id == runId);
                completedRun.SessionInvalidationPendingAt = null;
                completedRun.SessionInvalidationFailureCode = null;
                completedRun.CompletedAt = DateTimeOffset.UtcNow;
                if (failureCodeAfterInvalidation is null)
                {
                    completedRun.Status = "completed";
                    completedRun.FailureCode = null;
                    completedRun.FailureMessage = null;
                }
                else
                {
                    completedRun.Status = "failed";
                    completedRun.FailureCode = failureCodeAfterInvalidation;
                    completedRun.FailureMessage = GetSafeFailureMessage(
                        failureCodeAfterInvalidation
                    );
                }

                return true;
            },
            cancellationToken
        );
    }

    // Without a maintenance marker, a recovery_required run was left behind by a crash.
    private async Task MarkStaleRecoveryRequiredRunsAsync(CancellationToken cancellationToken)
    {
        await catalogStore.UpdateIfChangedAsync(
            catalog =>
            {
                var changed = false;
                foreach (
                    var run in catalog.Runs.Where(run =>
                        run.Operation == "restore" && run.Status == "recovery_required"
                    )
                )
                {
                    run.Status = "failed";
                    run.FailureCode = "restore_interrupted_recovered";
                    run.FailureMessage = GetSafeFailureMessage(run.FailureCode);
                    run.CompletedAt = DateTimeOffset.UtcNow;
                    changed = true;
                }

                return changed;
            },
            cancellationToken
        );
    }

    private async Task MarkRestoreTargetAppliedAsync(Guid runId, CancellationToken cancellationToken)
    {
        await catalogStore.UpdateAsync(
            catalog =>
            {
                var run = catalog.Runs.Single(item => item.Id == runId);
                run.RestoreTargetAppliedAt = DateTimeOffset.UtcNow;
                return true;
            },
            cancellationToken
        );
    }

    private async Task ClearRestoreTargetAppliedAsync(Guid runId, CancellationToken cancellationToken)
    {
        await catalogStore.UpdateIfChangedAsync(
            catalog =>
            {
                var run = catalog.Runs.SingleOrDefault(item => item.Id == runId);
                if (run?.RestoreTargetAppliedAt is null)
                {
                    return false;
                }

                run.RestoreTargetAppliedAt = null;
                return true;
            },
            cancellationToken
        );
    }

    private async Task MarkInterruptedRunsAsync(
        CancellationToken cancellationToken,
        List<Guid> failureNotificationRunIds
    )
    {
        if (operationCoordinator.MaintenanceMarkerExists)
        {
            return;
        }

        var interruptedRunIds = await catalogStore.UpdateAsync(
            catalog =>
            {
                var interrupted = new List<Guid>();
                foreach (var run in catalog.Runs.Where(run => run.Status == "running"))
                {
                    run.Status = "failed";
                    run.FailureCode = "operation_interrupted";
                    run.FailureMessage = "The operation was interrupted by a server restart.";
                    run.CompletedAt = DateTimeOffset.UtcNow;
                    interrupted.Add(run.Id);
                }

                return interrupted;
            },
            cancellationToken
        );
        failureNotificationRunIds.AddRange(interruptedRunIds);
    }

    private async Task ApplyRetentionAsync(
        Guid completedRunId,
        CancellationToken cancellationToken
    )
    {
        var catalog = await catalogStore.ReadAsync(cancellationToken);
        var toExpire = catalog.Runs
            .Where(run =>
                run.Operation == "backup"
                && IsCompletedBackup(run)
                && run.ArtifactFileName is not null
                && IsValidArtifactFileName(run)
            )
            .OrderByDescending(run => run.CompletedAt)
            .Skip(catalog.Settings.RetentionCount)
            .ToArray();
        var cleanupFailed = false;
        foreach (var oldBackup in toExpire)
        {
            try
            {
                File.Delete(GetArtifactPath(oldBackup));
                await catalogStore.UpdateAsync(
                    document =>
                    {
                        var run = document.Runs.Single(item => item.Id == oldBackup.Id);
                        run.Status = "expired";
                        run.ArtifactFileName = null;
                        run.Sha256 = null;
                        return true;
                    },
                    cancellationToken
                );
            }
            catch (IOException)
            {
                cleanupFailed = true;
            }
            catch (UnauthorizedAccessException)
            {
                cleanupFailed = true;
            }
        }

        if (cleanupFailed)
        {
            await MarkRetentionWarningAsync(completedRunId, cancellationToken);
        }
    }

    private async Task MarkRetentionWarningAsync(
        Guid completedRunId,
        CancellationToken cancellationToken
    )
    {
        await catalogStore.UpdateAsync(
            document =>
            {
                var run = document.Runs.SingleOrDefault(item => item.Id == completedRunId);
                if (run is not null && run.Status == "completed")
                {
                    run.Status = "completed_with_retention_warning";
                    run.FailureCode = "retention_cleanup_failed";
                }

                return true;
            },
            cancellationToken
        );
    }

    private async Task VerifyArtifactAsync(
        DatabaseBackupRunData run,
        string path,
        CancellationToken cancellationToken
    )
    {
        if (!DatabaseBackupCatalogStore.PathExists(path) || string.IsNullOrWhiteSpace(run.Sha256))
        {
            throw new DatabaseBackupServiceException(
                "backup_unavailable",
                StatusCodes.Status409Conflict
            );
        }

        var actualHash = await GetSha256Async(path, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(run.Sha256),
                Convert.FromHexString(actualHash)
            ))
        {
            throw new DatabaseBackupServiceException(
                "backup_integrity_failed",
                StatusCodes.Status409Conflict
            );
        }

        await backupProcess.ValidateBackupAsync(path, cancellationToken);
    }

    private async Task ApplyDatabaseMigrationsAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }

    private async Task EnsureDatabaseIsUsableAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
        if (!await context.Database.CanConnectAsync(cancellationToken))
        {
            throw new InvalidOperationException("The restored database is unavailable.");
        }

        var pendingMigrations = await context.Database.GetPendingMigrationsAsync(
            cancellationToken
        );
        if (pendingMigrations.Any())
        {
            throw new InvalidOperationException("The restored database schema is incompatible.");
        }
    }

    private async Task InvalidateUserSessionsAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var sessionInvalidator = scope.ServiceProvider.GetRequiredService<
            DatabaseRestoreSessionInvalidator
        >();
        await sessionInvalidator.InvalidateAllAsync(cancellationToken);
    }

    private async Task<string[]> GetAppliedMigrationsAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
        return (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
    }

    private async Task<string[]> GetAvailableMigrationsAsync()
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
        return context.Database.GetMigrations().ToArray();
    }

    private async Task<string[]> GetRecoveryAvailableMigrationsAsync(
        DatabaseBackupCatalog catalog,
        DatabaseBackupMaintenanceMarker marker
    )
    {
        var safetyBackup = catalog.Runs.SingleOrDefault(run =>
            run.Id == marker.SafetyBackupId && IsCompletedBackup(run)
        );
        if (safetyBackup is null)
        {
            throw new DatabaseBackupServiceException(
                "safety_backup_unavailable",
                StatusCodes.Status500InternalServerError
            );
        }

        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
        return context.Database.GetMigrations().ToArray();
    }

    private async Task MarkRunCompletedAsync(Guid runId, CancellationToken cancellationToken)
    {
        await catalogStore.UpdateAsync(
            catalog =>
            {
                var run = catalog.Runs.Single(item => item.Id == runId);
                run.Status = "completed";
                run.CompletedAt = DateTimeOffset.UtcNow;
                run.FailureCode = null;
                run.FailureMessage = null;
                return true;
            },
            cancellationToken
        );
    }

    private async Task MarkRunFailedAsync(
        Guid runId,
        string failureCode,
        string status,
        CancellationToken cancellationToken
    )
    {
        await catalogStore.UpdateAsync(
            catalog =>
            {
                var run = catalog.Runs.SingleOrDefault(item => item.Id == runId);
                if (run is not null)
                {
                    run.Status = status;
                    run.FailureCode = failureCode;
                    run.FailureMessage = GetSafeFailureMessage(failureCode);
                    run.CompletedAt = DateTimeOffset.UtcNow;
                }

                return true;
            },
            cancellationToken
        );
    }

    private async Task DispatchBackupFailureAsync(Guid runId)
    {
        try
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var userManager = scope.ServiceProvider.GetRequiredService<
                UserManager<ApplicationUser>
            >();
            var dispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();
            var superusers = await userManager.GetUsersInRoleAsync(SuperuserConstants.RoleName);
            var message = responseLocalizer[
                "DatabaseBackupFailureNotification",
                runId.ToString("N")[..8]
            ].Value;
            foreach (var user in superusers.Where(user => !user.IsDisabled))
            {
                await dispatcher.DispatchAsync(
                    new NotificationEvent(
                        user.Id,
                        NotificationEventTypes.BackupFailed,
                        message
                    )
                );
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Database backup failure notification dispatch failed ({ExceptionType})",
                exception.GetType().Name
            );
        }
    }

    private async Task EnsureStorageAvailableAsync(CancellationToken cancellationToken)
    {
        var result = await catalogStore.CheckStorageAsync(cancellationToken);
        if (!result.Available)
        {
            throw new DatabaseBackupServiceException(
                result.ErrorCode ?? "storage_unavailable",
                StatusCodes.Status503ServiceUnavailable
            );
        }
    }

    private static async Task CreateRestrictedEmptyFileAsync(
        string path,
        CancellationToken cancellationToken
    )
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous,
        };
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        await using var stream = new FileStream(path, options);
        await stream.FlushAsync(cancellationToken);
    }

    private static async Task<string> GetSha256Async(
        string path,
        CancellationToken cancellationToken
    )
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash);
    }

    private static void DeleteFileIfExists(string path)
    {
        if (DatabaseBackupCatalogStore.PathExists(path))
        {
            File.Delete(path);
        }
    }

    private void TryDeleteIncompleteArtifact(string path, Guid runId)
    {
        try
        {
            DeleteFileIfExists(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogError(
                "Failed to remove incomplete database backup artifact for run {RunId} ({ExceptionType})",
                runId,
                exception.GetType().Name
            );
        }
    }

    private static bool IsActive(DatabaseBackupRunData run) =>
        run.Status is "queued" or "running" or "recovery_required";

    private static bool IsCompletedBackup(DatabaseBackupRunData run) =>
        run.Status is "completed" or "completed_with_retention_warning";

    private static bool IsValidArtifactFileName(DatabaseBackupRunData run) =>
        string.Equals(
            run.ArtifactFileName,
            $"{run.Id:N}.dump",
            StringComparison.Ordinal
        );

    private string GetArtifactPath(DatabaseBackupRunData run) =>
        Path.Combine(catalogStore.DirectoryPath, run.ArtifactFileName!);

    private static DatabaseBackupRunData NewRun(
        string operation,
        string trigger,
        Guid? actorId
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            RequestedBy = actorId,
            Operation = operation,
            Trigger = trigger,
            Status = "queued",
            CreatedAt = DateTimeOffset.UtcNow,
        };

    private static DatabaseBackupSettingsResponse ToResponse(DatabaseBackupSettingsData settings) =>
        new(
            settings.ScheduleEnabled,
            settings.Frequency,
            settings.DayOfWeek?.ToString(),
            settings.ScheduledTime,
            settings.RetentionCount,
            settings.NextScheduledAt
        );

    private DatabaseBackupRunResponse ToResponse(
        DatabaseBackupRunData run,
        IReadOnlyCollection<string> availableMigrations
    )
    {
        var canRestore = run.Operation == "backup"
            && IsCompletedBackup(run)
            && IsValidArtifactFileName(run)
            && DatabaseBackupCatalogStore.PathExists(GetArtifactPath(run));
        var isSchemaOlder = run.Operation == "backup"
            && IsSchemaOlder(run.AppliedMigrations, availableMigrations);
        return new DatabaseBackupRunResponse(
            run.Id,
            run.TargetBackupId,
            run.Operation,
            run.Trigger,
            run.Status,
            run.CreatedAt,
            run.StartedAt,
            run.CompletedAt,
            run.SizeBytes,
            run.FailureCode,
            run.FailureMessage,
            canRestore,
            isSchemaOlder
        );
    }

    internal static bool IsSchemaOlder(
        IReadOnlyCollection<string> appliedMigrations,
        IReadOnlyCollection<string> availableMigrations
    ) =>
        appliedMigrations.Count > 0
        && appliedMigrations.All(migration =>
            availableMigrations.Contains(migration, StringComparer.Ordinal)
        )
        && availableMigrations.Any(migration =>
            !appliedMigrations.Contains(migration, StringComparer.Ordinal)
        );

    private static string GetSafeFailureMessage(string failureCode) =>
        failureCode switch
        {
            "database_tool_unavailable" => "PostgreSQL backup tools are unavailable.",
            "storage_permission_denied" => "The backup directory is not writable.",
            "storage_unavailable" => "The backup directory is unavailable.",
            "backup_archive_invalid" => "The created backup could not be validated.",
            "restore_recovery_required" => "Restore recovery is required before normal use can resume.",
            "restore_session_invalidation_required" =>
                "The database restore committed, but session invalidation is pending.",
            _ => "The database operation failed. Check the server configuration and logs.",
        };

    private static string GetFailureCode(Exception exception) =>
        exception switch
        {
            PostgresBackupCommandException commandException => commandException.FailureCode,
            DbUpdateConcurrencyException => "database_concurrency_conflict",
            PostgresException postgresException => postgresException.SqlState,
            UnauthorizedAccessException => "storage_permission_denied",
            IOException => "storage_unavailable",
            DatabaseBackupServiceException serviceException => serviceException.Code,
            _ => "operation_failed",
        };

    private static string? GetPostgresSqlState(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgresException)
            {
                return postgresException.SqlState;
            }
        }

        return null;
    }

    private static string? GetConcurrencyAffectedEntities(Exception exception)
    {
        if (exception is not DbUpdateConcurrencyException concurrencyException)
        {
            return null;
        }

        return string.Join(
            ", ",
            concurrencyException.Entries
                .Select(entry => $"{entry.Metadata.ClrType.Name}:{entry.State}")
                .Distinct(StringComparer.Ordinal)
                .OrderBy(entity => entity, StringComparer.Ordinal)
        );
    }

    private static DateTimeOffset GetNextScheduledAt(
        DateTimeOffset now,
        DatabaseBackupSettingsData settings
    )
    {
        var timeZone = TimeZoneInfo.Local;
        var localNow = TimeZoneInfo.ConvertTime(now, timeZone).DateTime;
        var scheduledTime = TimeOnly.ParseExact(
            settings.ScheduledTime,
            "HH:mm",
            System.Globalization.CultureInfo.InvariantCulture
        );
        var candidateDate = DateOnly.FromDateTime(localNow);
        if (settings.Frequency == "weekly")
        {
            var day = settings.DayOfWeek ?? DayOfWeek.Monday;
            var offset = ((int)day - (int)candidateDate.DayOfWeek + 7) % 7;
            candidateDate = candidateDate.AddDays(offset);
        }

        while (true)
        {
            var candidate = DateTime.SpecifyKind(
                candidateDate.ToDateTime(scheduledTime),
                DateTimeKind.Unspecified
            );
            while (timeZone.IsInvalidTime(candidate))
            {
                candidate = candidate.AddMinutes(1);
            }

            if (candidate > localNow)
            {
                return new DateTimeOffset(
                    TimeZoneInfo.ConvertTimeToUtc(candidate, timeZone),
                    TimeSpan.Zero
                );
            }

            candidateDate = candidateDate.AddDays(settings.Frequency == "weekly" ? 7 : 1);
        }
    }

    private async Task MarkRecoveredRestoreRunsAsync(
        Guid successfulRunId,
        CancellationToken cancellationToken
    )
    {
        await catalogStore.UpdateAsync(
            catalog =>
            {
                foreach (
                    var previousRun in catalog.Runs.Where(run =>
                        run.Operation == "restore"
                        && run.Id != successfulRunId
                        && run.Status == "recovery_required"
                    )
                )
                {
                    previousRun.Status = "failed";
                    previousRun.FailureCode = "recovered_by_later_restore";
                    previousRun.FailureMessage = "The database was recovered and is usable.";
                    previousRun.CompletedAt = DateTimeOffset.UtcNow;
                    previousRun.SessionInvalidationPendingAt = null;
                    previousRun.SessionInvalidationFailureCode = null;
                }

                return true;
            },
            cancellationToken
        );
    }

}
