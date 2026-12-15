namespace BudgetBoard.WebAPI.Services;

public sealed class DatabaseBackupOptions
{
    public const string DefaultDirectory = "/var/lib/budget-board/backups";

    public required string DirectoryPath { get; init; }

    public TimeSpan CatalogLockTimeout { get; init; } = TimeSpan.FromSeconds(30);
}
