namespace BudgetBoard.WebAPI.Models;

/// <summary>Minimal signed-in user state used while the database is being restored.</summary>
public sealed record ApplicationUserRecoveryStateResponse(
    Guid Id,
    string? Username,
    bool IsSuperuser
);
