using BudgetBoard.WebAPI.Models;

namespace BudgetBoard.WebAPI.Services;

public interface IDatabaseBackupService
{
    Task<DatabaseBackupsResponse> ReadAsync(CancellationToken cancellationToken);

    Task<DatabaseBackupSettingsResponse> UpdateSettingsAsync(
        DatabaseBackupSettingsRequest request,
        CancellationToken cancellationToken
    );

    Task<DatabaseBackupOperationResponse> CreateManualBackupAsync(
        Guid actorId,
        CancellationToken cancellationToken
    );

    Task<DatabaseBackupOperationResponse?> RestoreAsync(
        Guid backupId,
        Guid actorId,
        string confirmationPhrase,
        CancellationToken cancellationToken
    );

    Task<bool> DeleteBackupAsync(Guid backupId, CancellationToken cancellationToken);
}
