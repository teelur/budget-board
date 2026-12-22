namespace BudgetBoard.WebAPI.Services;

public interface IAppUpdateNotificationService
{
    Task CheckAsync(Guid userId, string currentVersion, CancellationToken cancellationToken);
}
