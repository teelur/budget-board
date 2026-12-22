namespace BudgetBoard.Database.Models;

/// <summary>Last update notification dispatched for a user and build channel.</summary>
public class AppUpdateNotificationState
{
    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; }

    public required string Channel { get; set; }

    public required string LatestVersion { get; set; }
}
