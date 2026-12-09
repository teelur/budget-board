using BudgetBoard.Service.Interfaces;
using BudgetBoard.WebAPI.Services;
using Quartz;

namespace BudgetBoard.WebAPI.Jobs;

[DisallowConcurrentExecution]
public class DemoResetJob(
    ILogger<DemoResetJob> logger,
    IDemoSeedService demoSeedService,
    IDatabaseOperationCoordinator operationCoordinator
) : IJob
{
    private readonly ILogger<DemoResetJob> _logger = logger;
    private readonly IDemoSeedService _demoSeedService = demoSeedService;
    private readonly IDatabaseOperationCoordinator _operationCoordinator = operationCoordinator;

    public async ValueTask Execute(
        IJobExecutionContext context,
        CancellationToken cancellationToken
    )
    {
        await using var operationLockLease =
            await _operationCoordinator.AcquireLongRunningOperationIfAvailableAsync(
            cancellationToken
        );
        if (operationLockLease is null)
        {
            return;
        }

        _logger.LogInformation("Demo reset job starting nightly database reset…");
        try
        {
            var errors = await _demoSeedService.ResetAndSeedAsync();
            if (errors.Count > 0)
            {
                _logger.LogWarning(
                    "Demo reset job completed with errors: {Errors}",
                    string.Join(", ", errors)
                );
            }
            else
            {
                _logger.LogInformation("Demo reset job completed successfully.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Demo reset job failed with an unhandled exception.");
        }
    }
}
