namespace BudgetBoard.Database.Models;

public class Value
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required decimal Amount { get; set; }

    public required DateOnly Date { get; set; }

    public required Guid AssetID { get; set; }

    public Asset? Asset { get; set; } = null;
}
