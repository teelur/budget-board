namespace BudgetBoard.Service.Models;

public class AccountNameToIDKeyValuePair
{
    public string AccountName { get; set; } = string.Empty;
    public Guid AccountID { get; set; } = Guid.Empty;
}
