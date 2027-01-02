namespace BudgetBoard.Service.Models;

public interface IAccountResponse
{
    public Guid ID { get; }
    public string Name { get; }
    public Guid InstitutionID { get; }
    public string Type { get; }
    public decimal CurrentBalance { get; }
    public DateOnly? BalanceDate { get; }
    public bool HideTransactions { get; }
    public bool HideAccount { get; }
    public DateTime? Deleted { get; }
    public int Index { get; }
    public decimal InterestRate { get; }
    public string Source { get; }
    public Guid UserID { get; }
}
