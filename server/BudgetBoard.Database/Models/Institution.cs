namespace BudgetBoard.Database.Models;

public class Institution : ISoftDeletable
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required string Name { get; set; }

    public int Index { get; set; } = 0;

    public DateTime? Deleted { get; set; } = null;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;

    public ICollection<Account> Accounts { get; set; } = [];
}
