using System.ComponentModel.DataAnnotations;

namespace BudgetBoard.WebAPI.Models;

public sealed record DatabaseBackupSettingsRequest
{
    public required bool ScheduleEnabled { get; init; }

    [Required]
    public required string Frequency { get; init; }

    public string? DayOfWeek { get; init; }

    [Required, RegularExpression(@"^(?:[01]\d|2[0-3]):[0-5]\d$")]
    public required string ScheduledTime { get; init; }

    [Range(1, int.MaxValue)]
    public required int RetentionCount { get; init; }
}

public sealed record DatabaseBackupRestoreRequest
{
    [Required]
    public required string ConfirmationPhrase { get; init; }
}

public sealed record DatabaseBackupSettingsResponse(
    bool ScheduleEnabled,
    string Frequency,
    string? DayOfWeek,
    string ScheduledTime,
    int RetentionCount,
    DateTimeOffset? NextScheduledAt
);

public sealed record DatabaseBackupRunResponse(
    Guid Id,
    Guid? TargetBackupId,
    string Operation,
    string Trigger,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    long? SizeBytes,
    string? FailureCode,
    string? FailureMessage,
    bool CanRestore,
    bool IsSchemaOlder
);

public sealed record DatabaseBackupsResponse(
    DatabaseBackupSettingsResponse Settings,
    bool StorageAvailable,
    string? StorageErrorCode,
    long? FreeSpaceBytes,
    bool HasActiveOperation,
    bool MaintenanceMode,
    IReadOnlyList<DatabaseBackupRunResponse> Runs
);

public sealed record DatabaseBackupOperationResponse(Guid Id, string Status);
