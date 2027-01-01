namespace BudgetBoard.Database.Models;

public class Category
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required string Value { get; set; }

    /// <summary>
    /// Name of the parent category, not its ID.
    /// </summary>
    public required string Parent { get; set; }

    public string CategoryType { get; set; } = string.Empty;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
