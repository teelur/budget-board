using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using System.Threading.RateLimiting;

namespace BudgetBoard.WebAPI.Middleware;

public sealed class DatabaseOperationLockMiddleware(
    RequestDelegate next,
    IDatabaseOperationCoordinator operationCoordinator,
    IStringLocalizer<ApiResponseStrings> localizer,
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

        using var requestLease = await requestConcurrencyLimiter.AcquireAsync(
            context,
            1,
            context.RequestAborted
        );
        if (!requestLease.IsAcquired)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = "1";
            return;
        }

        await using var lease = await operationCoordinator.TryAcquireApplicationRequestLockAsync(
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

        await next(context);
    }
}
