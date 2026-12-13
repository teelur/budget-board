using BudgetBoard.WebAPI.Resources;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.WebAPI.Middleware;

public sealed class DatabaseMaintenanceMiddleware(
    RequestDelegate next,
    Services.IDatabaseOperationCoordinator operationCoordinator,
    IStringLocalizer<ApiResponseStrings> localizer,
    ILogger<DatabaseMaintenanceMiddleware> logger
)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var isAllowedDuringMaintenance =
            context.GetEndpoint()?.Metadata.GetMetadata<AllowDuringDatabaseMaintenanceAttribute>()
            is not null;

        bool maintenanceMarkerExists;
        try
        {
            maintenanceMarkerExists = operationCoordinator.MaintenanceMarkerExists;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(
                "Database maintenance state could not be read ({ExceptionType})",
                exception.GetType().Name
            );
            if (!isAllowedDuringMaintenance)
            {
                await WriteUnavailableResponseAsync(context);
                return;
            }

            await next(context);
            return;
        }

        if (maintenanceMarkerExists && !isAllowedDuringMaintenance)
        {
            await WriteUnavailableResponseAsync(context);
            return;
        }

        await next(context);
    }

    private async Task WriteUnavailableResponseAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = "5";
        await context.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = localizer["DatabaseMaintenanceInProgress"].Value,
            },
            cancellationToken: context.RequestAborted
        );
    }
}
