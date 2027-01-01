namespace BudgetBoard.Database.Models;

/// <summary>
/// Represents the emoji a user has assigned to a transaction category.
/// </summary>
public class CategoryIcon
{
    public const int MaxIconLength = 32;

    public Guid ID { get; set; } = Guid.NewGuid();

    public required string Category { get; set; }

    public required string Icon { get; set; }

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
