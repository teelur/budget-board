namespace BudgetBoard.Database.Models;

public class AssetType
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required string Value { get; set; }

    /// <summary>
    /// Name of the parent asset type, not its ID.
    /// </summary>
    public string Parent { get; set; } = string.Empty;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
