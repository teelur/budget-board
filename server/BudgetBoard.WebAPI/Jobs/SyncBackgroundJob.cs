using System.Diagnostics;
using BudgetBoard.Database.Data;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Quartz;

namespace BudgetBoard.WebAPI.Jobs;

[DisallowConcurrentExecution]
public class SyncBackgroundJob(
    ILogger<SyncBackgroundJob> logger,
    UserDataContext userDataContext,
    ISyncService syncService,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IDatabaseOperationCoordinator operationCoordinator
) : IJob
{
    private readonly ILogger _logger = logger;
    private readonly UserDataContext _userDataContext = userDataContext;
    private readonly ISyncService _syncService = syncService;
    private readonly IStringLocalizer<ApiLogStrings> _logLocalizer = logLocalizer;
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

        var userIds = await _userDataContext
            .ApplicationUsers.Where(user => !user.IsDisabled)
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

        foreach (var userId in userIds)
        {
            using var syncActivity = new Activity("BudgetBoard.ScheduledAccountSync");
            syncActivity.SetIdFormat(ActivityIdFormat.W3C);
            syncActivity.Start();
            var syncAttemptId = syncActivity.TraceId.ToString();

            try
            {
                _logger.LogInformation(
                    "{LogMessage}",
                    _logLocalizer["SyncBackgroundJobStartLog", syncAttemptId]
                );

                var errors = await _syncService.SyncAsync(userId);

                if (errors.Count > 0)
                {
                    _logger.LogWarning(
                        "{LogMessage}",
                        _logLocalizer[
                            "SyncBackgroundJobCompletedWithErrorsLog",
                            syncAttemptId,
                            errors.Count
                        ]
                    );
                }
                else
                {
                    _logger.LogInformation(
                        "{LogMessage}",
                        _logLocalizer["SyncBackgroundJobSuccessLog", syncAttemptId]
                    );
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "{LogMessage}",
                    _logLocalizer["SyncBackgroundJobErrorLog", syncAttemptId]
                );
            }
        }
    }
}
