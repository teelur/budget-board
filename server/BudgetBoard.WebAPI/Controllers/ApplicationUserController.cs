using System.Security.Claims;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ApplicationUserController(
    ILogger<ApplicationUserController> logger,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IApplicationUserService applicationUserService,
    IOidcTokenService oidcTokenService,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IStringLocalizer<ApiResponseStrings> responseLocalizer
) : ApiControllerBase<ApplicationUserController>(logger, logLocalizer, responseLocalizer)
{
    [HttpGet]
    [Authorize]
    [AllowDuringDatabaseMaintenance]
    public async Task<IActionResult> Read()
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            return Ok(
                await applicationUserService.ReadApplicationUserAsync(parsedUserId, userManager)
            );
        });
    }

    [HttpGet("recovery-state")]
    [Authorize]
    [AllowDuringDatabaseMaintenance]
    [BypassDatabaseOperationLockDuringMaintenance]
    public IActionResult ReadRecoveryState()
    {
        if (
            !Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedUserId)
        )
        {
            return Unauthorized();
        }

        return Ok(
            new ApplicationUserRecoveryStateResponse(
                parsedUserId,
                User.FindFirstValue(ClaimTypes.Name),
                User.IsInRole(SuperuserConstants.RoleName)
            )
        );
    }

    [HttpPut]
    [Authorize]
    public async Task<IActionResult> Update([FromBody] ApplicationUserUpdateRequest newUser)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            await applicationUserService.UpdateApplicationUserAsync(parsedUserId, newUser);
            return Ok();
        });
    }

    [HttpGet]
    [Route("[action]")]
    public IActionResult IsSignedIn() => Ok(HttpContext.User?.Identity?.IsAuthenticated ?? false);

    [HttpDelete]
    [Route("[action]")]
    [Authorize]
    [RequireOidcEnabled]
    public async Task<IActionResult> DisconnectOidcLogin()
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            var user = await userManager.FindByIdAsync(parsedUserId.ToString());
            if (user is null)
            {
                return NotFound(ResponseLocalizer["UserNotFound"].Value);
            }

            await applicationUserService.DisconnectOidcLoginAsync(parsedUserId, userManager);
            await signInManager.RefreshSignInAsync(user);
            return Ok();
        });
    }

    [HttpPost]
    [Route("[action]")]
    [Authorize]
    [RequireOidcEnabled]
    public async Task<IActionResult> ConnectOidcLogin([FromBody] OidcCallbackRequest request)
    {
        return await HandleRequestAsync(async () =>
        {
            var userId = userManager.GetUserId(User);

            if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParse(userId, out var parsedUserId))
            {
                return Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(request.Code))
            {
                return BadRequest(ResponseLocalizer["AuthCodeRequired"].Value);
            }

            var principal = await oidcTokenService.ExchangeCodeForUserAsync(
                request.Code,
                request.RedirectUri
            );
            if (principal == null)
            {
                return StatusCode(500, ResponseLocalizer["AuthFailed"].Value);
            }

            if (await userManager.FindByIdAsync(parsedUserId.ToString()) is null)
            {
                return NotFound(ResponseLocalizer["UserNotFound"].Value);
            }

            var providerKey =
                principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? principal.FindFirst("sub")?.Value;
            if (string.IsNullOrWhiteSpace(providerKey))
            {
                return BadRequest(ResponseLocalizer["LoginFailed"].Value);
            }

            await applicationUserService.ConnectOidcLoginAsync(
                parsedUserId,
                providerKey,
                userManager
            );
            return Ok();
        });
    }
}
