using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Controllers;

[Route("api/[controller]")]
[ApiController]
public class SyncController(
    ILogger<SyncController> logger,
    UserManager<ApplicationUser> userManager,
    ISyncService syncService,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IStringLocalizer<ApiResponseStrings> responseLocalizer,
    IDatabaseOperationCoordinator operationCoordinator
) : ApiControllerBase<SyncController>(logger, logLocalizer, responseLocalizer)
{
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Sync(CancellationToken cancellationToken)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await using var operationLockLease =
                await operationCoordinator.AcquireLongRunningOperationLockAsync(
                cancellationToken
            );
            return Ok(await syncService.SyncAsync(parsedUserId));
        });
    }
}
