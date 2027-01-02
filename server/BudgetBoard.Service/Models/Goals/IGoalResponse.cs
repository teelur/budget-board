namespace BudgetBoard.Service.Models;

public interface IGoalResponse
{
    Guid ID { get; }
    string Name { get; }
    DateOnly CompleteDate { get; }
    bool IsCompleteDateEditable { get; }
    decimal Amount { get; }
    decimal InitialAmount { get; }
    decimal MonthlyContribution { get; }
    bool IsMonthlyContributionEditable { get; }
    decimal MonthlyContributionProgress { get; }
    decimal? InterestRate { get; }
    DateOnly? Completed { get; }
    decimal PercentComplete { get; }
    decimal CurrentAmount { get; }
    IEnumerable<IAccountResponse> Accounts { get; }
    Guid? CategoryID { get; }
    string? Category { get; }
    Guid UserID { get; }
    string? PayoffStrategy { get; }
    GoalForecastResponse? Forecast { get; }
}
