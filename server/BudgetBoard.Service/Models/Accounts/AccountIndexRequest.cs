namespace BudgetBoard.Service.Models;

public class AccountIndexRequest : IAccountIndexRequest
{
    public required Guid ID { get; set; }
    public required int Index { get; set; }
}
