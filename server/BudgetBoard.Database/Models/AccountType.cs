namespace BudgetBoard.Database.Models;

public class AccountType
{
    public Guid ID { get; set; } = Guid.NewGuid();

    public required string Value { get; set; }

    /// <summary>
    /// Name of the parent account type, not its ID.
    /// </summary>
    public string Parent { get; set; } = string.Empty;

    /// <summary>
    /// One of the AccountTypeClassification values.
    /// </summary>
    public AccountTypeClassification Classification { get; set; } = AccountTypeClassification.Asset;

    public required Guid UserID { get; set; }

    public ApplicationUser? User { get; set; } = null;
}
