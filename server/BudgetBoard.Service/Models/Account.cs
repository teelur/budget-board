using System.Text.Json.Serialization;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;

namespace BudgetBoard.Service.Models;

public interface IAccountCreateRequest
{
    public string Name { get; }
    public Guid InstitutionID { get; }
}

public class AccountCreateRequest() : IAccountCreateRequest
{
    public string Name { get; set; } = string.Empty;
    public required Guid InstitutionID { get; set; }
}

public interface IAccountResponse
{
    public Guid ID { get; }
    public string Name { get; }
    public Guid InstitutionID { get; }
    public string Type { get; }
    public decimal CurrentBalance { get; }
    public DateOnly? BalanceDate { get; }
    public bool HideTransactions { get; }
    public bool HideAccount { get; }
    public DateTime? Deleted { get; }
    public int Index { get; }
    public decimal InterestRate { get; }
    public string Source { get; }
    public Guid UserID { get; }
}

public class AccountResponse : IAccountResponse
{
    public AccountResponse(Account account, DateOnly asOfDate)
    {
        var balance = AccountBalanceHelpers.GetLatestBalanceOnOrBefore(account, asOfDate);

        ID = account.ID;
        Name = account.Name;
        InstitutionID = account.InstitutionID;
        Type = account.Type;
        CurrentBalance = balance?.Amount ?? 0;
        BalanceDate = balance?.Date;
        HideTransactions = account.HideTransactions;
        HideAccount = account.HideAccount;
        Deleted = account.Deleted;
        Index = account.Index;
        InterestRate = account.InterestRate;
        Source = EnumText<AccountSource>.From(account.Source);
        UserID = account.UserID;
    }

    public Guid ID { get; set; }
    public string Name { get; set; }
    public Guid InstitutionID { get; set; }
    public string Type { get; set; }
    public decimal CurrentBalance { get; set; }
    public DateOnly? BalanceDate { get; set; }
    public bool HideTransactions { get; set; }
    public bool HideAccount { get; set; }
    public DateTime? Deleted { get; set; }
    public int Index { get; set; }
    public decimal InterestRate { get; set; }
    public string Source { get; set; }
    public Guid UserID { get; set; }
}

public interface IAccountUpdateRequest
{
    public Guid ID { get; }
    public OptionalField<string> Name { get; }
    public OptionalField<string> Type { get; }
    public OptionalField<bool> HideTransactions { get; }
    public OptionalField<bool> HideAccount { get; }
    public OptionalField<decimal> InterestRate { get; }
    public OptionalField<string> Source { get; }
}

public class AccountUpdateRequest() : IAccountUpdateRequest
{
    public required Guid ID { get; set; }
    public OptionalField<string> Name { get; set; }
    public OptionalField<string> Type { get; set; }
    public OptionalField<bool> HideTransactions { get; set; }
    public OptionalField<bool> HideAccount { get; set; }
    public OptionalField<decimal> InterestRate { get; set; }
    public OptionalField<string> Source { get; set; }
}

public interface IAccountIndexRequest
{
    public Guid ID { get; }
    public int Index { get; }
}

public class AccountIndexRequest : IAccountIndexRequest
{
    public required Guid ID { get; set; }
    public required int Index { get; set; }
}
