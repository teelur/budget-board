using System.Text.Json.Serialization;
using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class AccountTypeBase : IAccountType
{
    public string Value { get; set; }
    public string Parent { get; set; }
    public string Classification { get; set; }

    [JsonConstructor]
    public AccountTypeBase()
    {
        Value = string.Empty;
        Parent = string.Empty;
        Classification = EnumText<AccountTypeClassification>.From(AccountTypeClassification.Asset);
    }
}
