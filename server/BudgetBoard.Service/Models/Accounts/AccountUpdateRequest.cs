namespace BudgetBoard.Service.Models;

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
