using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;

namespace BudgetBoard.Service.Models;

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
