using BudgetBoard.Service.Interfaces;
using BudgetBoard.WebAPI.Services;

namespace BudgetBoard.WebAPI.Jobs;

public class TransactionImportWorker(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<TransactionImportWorker> logger,
    IDatabaseOperationCoordinator operationCoordinator
) : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var operationLockLease =
                    await operationCoordinator.TryAcquireLongRunningOperationIfAvailableAsync(
                    stoppingToken
                );
                if (operationLockLease is null)
                {
                    await Task.Delay(IdleDelay, stoppingToken);
                    continue;
                }

                bool processedJob;
                await using (operationLockLease)
                {
                    using var scope = serviceScopeFactory.CreateScope();
                    var importService =
                        scope.ServiceProvider.GetRequiredService<ITransactionImportService>();
                    processedJob = await importService.ProcessNextAsync(stoppingToken);
                }

                if (!processedJob)
                {
                    await Task.Delay(IdleDelay, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Transaction import worker iteration failed");
                await Task.Delay(IdleDelay, stoppingToken);
            }
        }
    }
}
