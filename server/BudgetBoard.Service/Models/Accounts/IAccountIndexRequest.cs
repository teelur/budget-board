namespace BudgetBoard.Service.Models;

public interface IAccountIndexRequest
{
    public Guid ID { get; }
    public int Index { get; }
}
