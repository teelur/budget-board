using BudgetBoard.Database.Models;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Controllers;

[Route("api/app-update/notification")]
[ApiController]
[Authorize]
public sealed class AppUpdateNotificationController(
    ILogger<AppUpdateNotificationController> logger,
    UserManager<ApplicationUser> userManager,
    IAppUpdateNotificationService service,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IStringLocalizer<ApiResponseStrings> responseLocalizer
) : ApiControllerBase<AppUpdateNotificationController>(logger, logLocalizer, responseLocalizer)
{
    /// <summary>Checks for a newer build and dispatches an update notification once per version.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public Task<IActionResult> Check(
        [FromBody] AppUpdateNotificationRequest request,
        CancellationToken cancellationToken
    ) =>
        HandleRequestAsync(async () =>
        {
            if (!Guid.TryParse(userManager.GetUserId(User), out var userId))
                return Unauthorized();
            if (
                string.IsNullOrWhiteSpace(request.CurrentVersion)
                || request.CurrentVersion.Length > 128
            )
                return BadRequest();
            await service.CheckAsync(userId, request.CurrentVersion.Trim(), cancellationToken);
            return NoContent();
        });
}
