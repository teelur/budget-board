namespace BudgetBoard.Service.Models;

public interface IGoalUpdateRequest
{
    Guid ID { get; }
    string? Name { get; }
    OptionalField<DateOnly?> CompleteDate { get; }
    decimal? Amount { get; }
    OptionalField<decimal?> MonthlyContribution { get; }
    OptionalField<string?> PayoffStrategy { get; }
    IEnumerable<Guid>? AccountIds { get; }
}
