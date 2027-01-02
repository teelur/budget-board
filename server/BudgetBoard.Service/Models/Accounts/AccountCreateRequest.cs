namespace BudgetBoard.Service.Models;

public class AccountCreateRequest() : IAccountCreateRequest
{
    public string Name { get; set; } = string.Empty;
    public required Guid InstitutionID { get; set; }
}
