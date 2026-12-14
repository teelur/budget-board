using Microsoft.AspNetCore.Http;

namespace BudgetBoard.WebAPI.Middleware;

internal static class DatabaseMaintenanceRecoveryRequest
{
    public static void Mark(HttpContext context) =>
        context.Items[typeof(DatabaseMaintenanceRecoveryRequest)] = true;

    public static bool IsActive(HttpContext context) =>
        context.Items.ContainsKey(typeof(DatabaseMaintenanceRecoveryRequest));
}
