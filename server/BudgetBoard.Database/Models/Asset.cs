namespace BudgetBoard.Database.Models;

public class Asset : ISoftDeletable
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required string Name { get; set; }

    public DateOnly? PurchaseDate { get; set; } = null;

    public decimal? PurchasePrice { get; set; } = null;

    public DateOnly? SellDate { get; set; } = null;

    public decimal? SellPrice { get; set; } = null;

    public bool Hide { get; set; } = false;

    public DateTime? Deleted { get; set; } = null;

    public int Index { get; set; } = 0;

    public string Type { get; set; } = string.Empty;

    public ICollection<Value> Values { get; set; } = [];

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
