namespace BudgetBoard.Database.Models;

public class AutoCategorizerModel
{
    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; }

    /// <summary>
    /// The serialized ML.NET model.
    /// </summary>
    public required byte[] Data { get; set; }
}
