namespace BudgetBoard.Service.Models;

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
