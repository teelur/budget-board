namespace BudgetBoard.WebAPI.Middleware;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class BypassDatabaseOperationLockDuringMaintenanceAttribute : Attribute { }
