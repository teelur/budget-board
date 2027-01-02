namespace BudgetBoard.Database.Models;

/// <summary>
/// Deleting one of these keeps it, so that it can be restored.
/// </summary>
public interface ISoftDeletable
{
    /// <summary>When it was deleted, or null if it has not been.</summary>
    DateTime? Deleted { get; set; }
}
