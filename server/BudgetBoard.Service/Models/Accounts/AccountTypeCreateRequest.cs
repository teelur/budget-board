using System.Text.Json.Serialization;
using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class AccountTypeCreateRequest : IAccountTypeCreateRequest
{
    public string Value { get; set; }
    public string Parent { get; set; }
    public string Classification { get; set; }

    [JsonConstructor]
    public AccountTypeCreateRequest()
    {
        Value = string.Empty;
        Parent = string.Empty;
        Classification = EnumText<AccountTypeClassification>.From(AccountTypeClassification.Asset);
    }
}
