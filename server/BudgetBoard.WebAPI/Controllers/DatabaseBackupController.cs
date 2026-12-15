using BudgetBoard.Database.Models;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Controllers;

[ApiController]
[Route("api/admin/database-backups")]
[AllowDuringDatabaseMaintenance]
[Authorize(Policy = SuperuserConstants.PolicyName)]
public sealed class DatabaseBackupController(
    IDatabaseBackupService service,
    UserManager<ApplicationUser> userManager,
    IStringLocalizer<ApiResponseStrings> localizer
) : ControllerBase
{
    [HttpGet]
    [EnableRateLimiting("database-backup-read")]
    [BypassDatabaseOperationLockDuringMaintenance]
    public async Task<IActionResult> Read(CancellationToken cancellationToken)
    {
        return await ExecuteAsync(
            async () => Ok(await service.ReadAsync(cancellationToken))
        );
    }

    [HttpPut("settings")]
    [EnableRateLimiting("superuser-management")]
    public async Task<IActionResult> UpdateSettings(
        [FromBody] DatabaseBackupSettingsRequest request,
        CancellationToken cancellationToken
    )
    {
        return await ExecuteAsync(
            async () => Ok(await service.UpdateSettingsAsync(request, cancellationToken))
        );
    }

    [HttpPost]
    [EnableRateLimiting("superuser-management")]
    public async Task<IActionResult> CreateManualBackup(CancellationToken cancellationToken)
    {
        var actorId = GetActorId();
        if (actorId is null)
        {
            return Unauthorized();
        }

        return await ExecuteAsync(
            async () =>
                Accepted(
                    await service.CreateManualBackupAsync(actorId.Value, cancellationToken)
                )
        );
    }

    [HttpPost("{backupId:guid}/restore")]
    [EnableRateLimiting("superuser-management")]
    [BypassDatabaseOperationLockDuringMaintenance]
    public async Task<IActionResult> Restore(
        Guid backupId,
        [FromBody] DatabaseBackupRestoreRequest request,
        CancellationToken cancellationToken
    )
    {
        var actorId = GetActorId();
        if (actorId is null)
        {
            return Unauthorized();
        }

        return await ExecuteAsync(async () =>
        {
            var result = await service.RestoreAsync(
                backupId,
                actorId.Value,
                request.ConfirmationPhrase,
                cancellationToken
            );
            return result is null ? NotFound() : Accepted(result);
        });
    }

    [HttpDelete("{backupId:guid}")]
    [EnableRateLimiting("superuser-management")]
    public async Task<IActionResult> Delete(Guid backupId, CancellationToken cancellationToken)
    {
        return await ExecuteAsync(async () =>
        {
            var deleted = await service.DeleteBackupAsync(backupId, cancellationToken);
            return deleted ? NoContent() : NotFound();
        });
    }

    private Guid? GetActorId()
    {
        var actorId = userManager.GetUserId(User);
        return Guid.TryParse(actorId, out var parsedActorId) ? parsedActorId : null;
    }

    private async Task<IActionResult> ExecuteAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (DatabaseBackupServiceException exception)
        {
            return Problem(
                detail: exception.Code,
                statusCode: exception.StatusCode,
                title: localizer["DatabaseBackupOperationFailed"].Value
            );
        }
    }
}
