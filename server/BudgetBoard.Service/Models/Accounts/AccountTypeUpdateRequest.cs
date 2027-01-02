namespace BudgetBoard.Service.Models;

public class AccountTypeUpdateRequest : IAccountTypeUpdateRequest
{
    public required Guid ID { get; set; }
    public string? Value { get; set; }
    public string? Parent { get; set; }
    public string? Classification { get; set; }
}
