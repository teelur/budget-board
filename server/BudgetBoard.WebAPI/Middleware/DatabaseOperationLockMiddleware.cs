using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.Threading.RateLimiting;

namespace BudgetBoard.WebAPI.Middleware;

public sealed class DatabaseOperationLockMiddleware(
    RequestDelegate next,
    IDatabaseOperationCoordinator operationCoordinator,
    IStringLocalizer<ApiResponseStrings> localizer,
    ILogger<DatabaseOperationLockMiddleware> logger,
    PartitionedRateLimiter<HttpContext> requestConcurrencyLimiter
)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var requestLease = await requestConcurrencyLimiter.AcquireAsync(
            context,
            1,
            context.RequestAborted
        );
        await using var admission = new DatabaseRequestAdmission(requestLease);
        if (!requestLease.IsAcquired)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = "1";
            return;
        }

        var endpointMetadata = context.GetEndpoint()?.Metadata;
        var canBypassApplicationLock =
            endpointMetadata?.GetMetadata<AllowDuringDatabaseMaintenanceAttribute>() is not null
            && endpointMetadata?.GetMetadata<BypassDatabaseOperationLockDuringMaintenanceAttribute>()
                is not null;
        if (canBypassApplicationLock)
        {
            bool maintenanceMarkerExists;
            try
            {
                maintenanceMarkerExists = operationCoordinator.MaintenanceMarkerExists;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(
                    "Database maintenance state could not be read before acquiring the application lock ({ExceptionType})",
                    exception.GetType().Name
                );
                maintenanceMarkerExists = false;
            }

            if (maintenanceMarkerExists)
            {
                DatabaseMaintenanceRecoveryRequest.Mark(context);
                await next(context);
                return;
            }
        }

        var lease = await operationCoordinator.TryAcquireApplicationRequestLockAsync(
            context.RequestAborted
        );
        if (lease is null)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.RetryAfter = "5";
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status503ServiceUnavailable,
                    Title = localizer["DatabaseOperationInProgress"].Value,
                },
                cancellationToken: context.RequestAborted
            );
            return;
        }

        admission.SetDatabaseLease(lease);
        context.Features.Set(admission);
        await next(context);
    }
}
