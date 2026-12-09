using BudgetBoard.WebAPI.Resources;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Middleware;

public sealed class DatabaseMaintenanceMiddleware(
    RequestDelegate next,
    Services.IDatabaseOperationCoordinator operationCoordinator,
    IStringLocalizer<ApiResponseStrings> localizer
)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var isAllowedDuringMaintenance =
            context.GetEndpoint()?.Metadata.GetMetadata<AllowDuringDatabaseMaintenanceAttribute>()
            is not null;
        if (
            operationCoordinator.MaintenanceMarkerExists
            && !isAllowedDuringMaintenance
        )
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
            return;
        }

        await next(context);
    }
}
