namespace BudgetBoard.Service.Models;

public class GoalUpdateRequest : IGoalUpdateRequest
{
    public Guid ID { get; set; }
    public string? Name { get; set; } = string.Empty;
    public OptionalField<DateOnly?> CompleteDate { get; set; } = new OptionalField<DateOnly?>();
    public decimal? Amount { get; set; } = null;
    public OptionalField<decimal?> MonthlyContribution { get; set; } =
        new OptionalField<decimal?>();
    public OptionalField<string?> PayoffStrategy { get; set; } = new OptionalField<string?>();

    /// <summary>
    /// Replaces the goal's accounts. Null leaves them unchanged. Only goals with a category can
    /// change accounts, because the others are measured by the balance of their accounts.
    /// </summary>
    public IEnumerable<Guid>? AccountIds { get; set; } = null;
}
