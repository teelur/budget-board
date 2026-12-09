namespace BudgetBoard.WebAPI.Services;

public interface IPostgresBackupProcess
{
    Task CreateBackupAsync(string outputPath, CancellationToken cancellationToken);

    Task ValidateBackupAsync(string archivePath, CancellationToken cancellationToken);

    Task RestoreBackupAsync(string archivePath, CancellationToken cancellationToken);
}
