using BudgetBoard.Database.Data;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.WebAPI.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Quartz;

namespace BudgetBoard.WebAPI.Jobs;

[DisallowConcurrentExecution]
public class SyncBackgroundJob(
    ILogger<SyncBackgroundJob> logger,
    UserDataContext userDataContext,
    ISyncService simpleFinService,
    IStringLocalizer<ApiLogStrings> logLocalizer
) : IJob
{
    private readonly ILogger _logger = logger;
    private readonly UserDataContext _userDataContext = userDataContext;
    private readonly ISyncService _simpleFinService = simpleFinService;
    private readonly IStringLocalizer<ApiLogStrings> _logLocalizer = logLocalizer;

    public async ValueTask Execute(
        IJobExecutionContext context,
        CancellationToken cancellationToken
    )
    {
        var users = _userDataContext
            .ApplicationUsers
            .Where(user => !user.IsDisabled)
            .Include(user => user.Accounts)
            .ThenInclude(a => a.Transactions)
            .Include(user => user.Accounts)
            .ThenInclude(a => a.Balances)
            .Include(user => user.Institutions)
            .AsSplitQuery()
            .ToList();

        foreach (var user in users)
        {
            try
            {
                _logger.LogInformation(
                    "{LogMessage}",
                    _logLocalizer["SyncBackgroundJobStartLog", user.Email ?? string.Empty]
                );

                await _simpleFinService.SyncAsync(user.Id);

                _logger.LogInformation(
                    "{LogMessage}",
                    _logLocalizer["SyncBackgroundJobSuccessLog", user.Email ?? string.Empty]
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "{LogMessage}",
                    _logLocalizer["SyncBackgroundJobErrorLog", user.Email ?? string.Empty]
                );
            }
        }
    }
}
