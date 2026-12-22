using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Npgsql;

namespace BudgetBoard.WebAPI.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public sealed class InboxNotificationController(
    ILogger<InboxNotificationController> logger,
    UserManager<ApplicationUser> userManager,
    IInboxNotificationService service,
    InboxNotificationBroadcaster broadcaster,
    IDatabaseOperationCoordinator coordinator,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IStringLocalizer<ApiResponseStrings> responseLocalizer
) : ApiControllerBase<InboxNotificationController>(logger, logLocalizer, responseLocalizer)
{
    [HttpGet]
    public Task<IActionResult> Read(
        [FromQuery] DateTimeOffset? beforeTime,
        [FromQuery] Guid? beforeId,
        CancellationToken cancellationToken
    ) =>
        HandleRequestAsync(async () =>
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();
            if (beforeTime.HasValue != beforeId.HasValue)
                return BadRequest();
            return Ok(await service.ReadAsync(userId, beforeTime, beforeId, cancellationToken));
        });

    [HttpGet("unread-count")]
    public Task<IActionResult> CountUnread(CancellationToken cancellationToken) =>
        HandleRequestAsync(async () =>
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();
            return Ok(
                new InboxUnreadCountResponse(
                    await service.CountUnreadAsync(userId, cancellationToken)
                )
            );
        });

    [HttpPost("read")]
    public Task<IActionResult> MarkRead(
        [FromBody] InboxReadRequest request,
        CancellationToken cancellationToken
    ) =>
        HandleRequestAsync(async () =>
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();
            if (request.Ids is null || request.Ids.Length is 0 or > 100)
                return BadRequest();
            await service.MarkReadAsync(userId, request.Ids, cancellationToken);
            return NoContent();
        });

    [HttpPost("read-all")]
    public Task<IActionResult> MarkAllRead(CancellationToken cancellationToken) =>
        HandleRequestAsync(async () =>
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();
            await service.MarkReadAsync(userId, null, cancellationToken);
            return NoContent();
        });

    [HttpDelete("{id:guid}")]
    public Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        HandleRequestAsync(async () =>
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();
            return await service.DeleteAsync(userId, id, cancellationToken)
                ? NoContent()
                : NotFound();
        });

    [HttpDelete]
    public Task<IActionResult> DeleteAll(CancellationToken cancellationToken) =>
        HandleRequestAsync(async () =>
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();
            await service.DeleteAllAsync(userId, cancellationToken);
            return NoContent();
        });

    [HttpGet("preferences")]
    public Task<IActionResult> ReadPreferences(CancellationToken cancellationToken) =>
        HandleRequestAsync(async () =>
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();
            return Ok(await service.ReadPreferencesAsync(userId, cancellationToken));
        });

    [HttpPut("preferences")]
    public Task<IActionResult> SetPreferences(
        [FromBody] InboxPreferencesRequest request,
        CancellationToken cancellationToken
    ) =>
        HandleRequestAsync(async () =>
        {
            if (!TryGetUserId(out var userId))
                return Unauthorized();
            if (
                request.EnabledEventTypes is null
                || request.EnabledEventTypes.Any(type => !NotificationEventTypes.All.Contains(type))
                || request.EnabledEventTypes.Distinct(StringComparer.Ordinal).Count()
                    != request.EnabledEventTypes.Length
            )
                return BadRequest();
            await service.SetPreferencesAsync(userId, request.EnabledEventTypes, cancellationToken);
            return NoContent();
        });

    [HttpGet("stream")]
    public async Task Stream(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var admission = HttpContext.Features.Get<DatabaseRequestAdmission>();
        if (admission is null)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        using var subscription = broadcaster.Subscribe(userId);
        if (subscription is null)
        {
            Response.StatusCode = StatusCodes.Status429TooManyRequests;
            Response.Headers.RetryAfter = "5";
            return;
        }

        await admission.DisposeAsync();
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Append("X-Accel-Buffering", "no");
        try
        {
            await Response.WriteAsync("retry: 3000\n\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);
            var expiresAt = DateTimeOffset.UtcNow.AddMinutes(1);
            var nextHeartbeat = DateTimeOffset.UtcNow.AddSeconds(15);
            while (!cancellationToken.IsCancellationRequested && DateTimeOffset.UtcNow < expiresAt)
            {
                using var heartbeat = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken
                );
                var wait = nextHeartbeat - DateTimeOffset.UtcNow;
                heartbeat.CancelAfter(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
                try
                {
                    await subscription.WaitAsync(heartbeat.Token);
                    await Response.WriteAsync("event: changed\ndata: 1\n\n", cancellationToken);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                { }

                if (DateTimeOffset.UtcNow >= nextHeartbeat)
                {
                    await using (
                        var lease = await coordinator.TryAcquireApplicationRequestLockAsync(
                            cancellationToken
                        )
                    )
                    {
                        if (lease is null || coordinator.MaintenanceMarkerExists)
                            break;
                    }
                    await Response.WriteAsync(": heartbeat\n\n", cancellationToken);
                    nextHeartbeat = DateTimeOffset.UtcNow.AddSeconds(15);
                }
                await Response.Body.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or NpgsqlException)
        {
            Logger.LogWarning(
                "Inbox notification stream ended ({ExceptionType})",
                exception.GetType().Name
            );
        }
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(userManager.GetUserId(User), out userId);
}
