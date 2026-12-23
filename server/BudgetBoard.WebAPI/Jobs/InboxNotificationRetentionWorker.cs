using BudgetBoard.Database.Data;
using BudgetBoard.WebAPI.Services;

namespace BudgetBoard.WebAPI.Jobs;

public sealed class InboxNotificationRetentionWorker(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<InboxNotificationRetentionWorker> logger,
    IDatabaseOperationCoordinator operationCoordinator
) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var operationLockLease =
                    await operationCoordinator.TryAcquireLongRunningOperationIfAvailableAsync(
                        stoppingToken
                    );
                if (operationLockLease is null)
                {
                    await Task.Delay(CleanupInterval, stoppingToken);
                    continue;
                }

                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var context = scope.ServiceProvider.GetRequiredService<UserDataContext>();
                var retention = new InboxNotificationRetentionService(context);
                await retention.PruneAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "Inbox notification retention cleanup failed ({ExceptionType})",
                    exception.GetType().Name
                );
            }

            try
            {
                await Task.Delay(CleanupInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }
    }
}
