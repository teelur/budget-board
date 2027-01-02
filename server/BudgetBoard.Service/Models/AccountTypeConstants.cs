using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public static class AccountTypeConstants
{
    private static readonly string _asset = EnumText<AccountTypeClassification>.From(
        AccountTypeClassification.Asset
    );
    private static readonly string _liability = EnumText<AccountTypeClassification>.From(
        AccountTypeClassification.Liability
    );

    public static readonly IEnumerable<IAccountType> DefaultAccountTypes = new List<IAccountType>(
        [
            new AccountTypeBase
            {
                Value = "Depository",
                Parent = "",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Checking",
                Parent = "Depository",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Savings",
                Parent = "Depository",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Money Market",
                Parent = "Depository",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Certificate of Deposit",
                Parent = "Depository",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Credit",
                Parent = "",
                Classification = _liability,
            },
            new AccountTypeBase
            {
                Value = "Credit Card",
                Parent = "Credit",
                Classification = _liability,
            },
            new AccountTypeBase
            {
                Value = "Line of Credit",
                Parent = "Credit",
                Classification = _liability,
            },
            new AccountTypeBase
            {
                Value = "Loan",
                Parent = "",
                Classification = _liability,
            },
            new AccountTypeBase
            {
                Value = "Auto",
                Parent = "Loan",
                Classification = _liability,
            },
            new AccountTypeBase
            {
                Value = "Student",
                Parent = "Loan",
                Classification = _liability,
            },
            new AccountTypeBase
            {
                Value = "Personal",
                Parent = "Loan",
                Classification = _liability,
            },
            new AccountTypeBase
            {
                Value = "Home Equity",
                Parent = "Loan",
                Classification = _liability,
            },
            new AccountTypeBase
            {
                Value = "Mortgage",
                Parent = "Loan",
                Classification = _liability,
            },
            new AccountTypeBase
            {
                Value = "Investment",
                Parent = "",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "401k",
                Parent = "Investment",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Traditional IRA",
                Parent = "Investment",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Roth IRA",
                Parent = "Investment",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Rollover IRA",
                Parent = "Investment",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "529",
                Parent = "Investment",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "HSA",
                Parent = "Investment",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "ESPP",
                Parent = "Investment",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Trust",
                Parent = "Investment",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Taxable",
                Parent = "Investment",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Cash",
                Parent = "",
                Classification = _asset,
            },
            new AccountTypeBase
            {
                Value = "Cryptocurrency",
                Parent = "",
                Classification = _asset,
            },
        ]
    );
}
