namespace BudgetBoard.Service.Models;

public interface ISimpleFinAccountResponse
{
    public Guid ID { get; }
    public string SyncID { get; }
    public string Name { get; }
    public string Currency { get; }
    public decimal Balance { get; }
    public DateTime BalanceDate { get; }
    public DateTime? LastSync { get; }
    public DateOnly? SyncStartDate { get; }
    public Guid? OrganizationId { get; }
    public Guid? LinkedAccountId { get; }
}
