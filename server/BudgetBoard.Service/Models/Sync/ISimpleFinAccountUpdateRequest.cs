namespace BudgetBoard.Service.Models;

public interface ISimpleFinAccountUpdateRequest
{
    public Guid ID { get; }
    public string SyncID { get; }
    public string Name { get; }
    public string Currency { get; }
    public decimal Balance { get; }
    public DateTime BalanceDate { get; }
    public DateTime? LastSync { get; }
}
