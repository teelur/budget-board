using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class AccountTypeResponse : IAccountTypeResponse
{
    public Guid ID { get; set; }
    public string Value { get; set; }
    public string Parent { get; set; }
    public string Classification { get; set; }

    public AccountTypeResponse(AccountType accountType)
    {
        ID = accountType.ID;
        Value = accountType.Value;
        Parent = accountType.Parent;
        Classification = EnumText<AccountTypeClassification>.From(accountType.Classification);
    }

    public AccountTypeResponse(IAccountType accountType)
    {
        ID = Guid.Empty;
        Value = accountType.Value;
        Parent = accountType.Parent;
        Classification = accountType.Classification;
    }
}
