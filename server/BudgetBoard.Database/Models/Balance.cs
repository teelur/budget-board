namespace BudgetBoard.Database.Models;

public class Balance
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required decimal Amount { get; set; }

    public required DateOnly Date { get; set; }

    public required Guid AccountID { get; set; }

    public Account? Account { get; set; } = null;
}
