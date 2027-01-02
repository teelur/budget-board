using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public class GoalResponse : IGoalResponse
{
    public Guid ID { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public DateOnly CompleteDate { get; set; } = DateOnly.FromDateTime(DateTime.UnixEpoch);
    public bool IsCompleteDateEditable { get; set; } = false;
    public decimal Amount { get; set; } = 0.0M;
    public decimal InitialAmount { get; set; } = 0.0M;
    public decimal MonthlyContribution { get; set; } = 0.0M;
    public bool IsMonthlyContributionEditable { get; set; } = false;
    public decimal MonthlyContributionProgress { get; set; } = 0.0M;
    public decimal? InterestRate { get; set; } = null;
    public DateOnly? Completed { get; set; } = null;
    public decimal PercentComplete { get; set; } = 0.0M;
    public decimal CurrentAmount { get; set; } = 0.0M;
    public IEnumerable<IAccountResponse> Accounts { get; set; } = [];
    public Guid? CategoryID { get; set; } = null;
    public string? Category { get; set; } = null;
    public Guid UserID { get; set; } = Guid.NewGuid();
    public string? PayoffStrategy { get; set; } = null;
    public GoalForecastResponse? Forecast { get; set; } = null;

    public GoalResponse(Goal goal, DateOnly asOfDate)
    {
        ID = goal.ID;
        Name = goal.Name;
        CompleteDate = goal.CompleteDate ?? DateOnly.FromDateTime(DateTime.UnixEpoch);
        IsCompleteDateEditable = goal.CompleteDate != null;
        Amount = goal.Amount;
        InitialAmount = goal.InitialAmount;
        MonthlyContribution = goal.MonthlyContribution ?? 0;
        IsMonthlyContributionEditable = goal.MonthlyContribution != null;
        MonthlyContributionProgress = 0;
        InterestRate = null;
        Completed = goal.Completed;
        PercentComplete = 0.0M;
        CurrentAmount = 0.0M;
        Accounts = goal.Accounts.Select(a => new AccountResponse(a, asOfDate));
        CategoryID = goal.CategoryID;
        Category = goal.Category?.Value;
        UserID = goal.UserID;
        PayoffStrategy = goal.PayoffStrategy is { } strategy
            ? EnumText<GoalPayoffStrategy>.From(strategy)
            : null;
    }
}
