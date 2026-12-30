using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Models;

public interface IGoalCreateRequest
{
    string Name { get; }
    DateOnly? CompleteDate { get; }
    decimal Amount { get; }
    bool ApplyExistingBalanceTowardsGoal { get; }
    decimal? MonthlyContribution { get; }
    IEnumerable<Guid> AccountIds { get; }
    string? PayoffStrategy { get; }
}

public class GoalCreateRequest : IGoalCreateRequest
{
    public required string Name { get; set; }
    public DateOnly? CompleteDate { get; set; } = null;
    public required decimal Amount { get; set; } = 0.0M;
    public bool ApplyExistingBalanceTowardsGoal { get; set; } = false;
    public decimal? MonthlyContribution { get; set; } = null;
    public required IEnumerable<Guid> AccountIds { get; set; } = [];
    public string? PayoffStrategy { get; set; } = null;
}

public interface IGoalUpdateRequest
{
    Guid ID { get; }
    string? Name { get; }
    OptionalField<DateOnly?> CompleteDate { get; }
    decimal? Amount { get; }
    OptionalField<decimal?> MonthlyContribution { get; }
    OptionalField<string?> PayoffStrategy { get; }
}

public class GoalUpdateRequest : IGoalUpdateRequest
{
    public Guid ID { get; set; }
    public string? Name { get; set; } = string.Empty;
    public OptionalField<DateOnly?> CompleteDate { get; set; } = new OptionalField<DateOnly?>();
    public decimal? Amount { get; set; } = null;
    public OptionalField<decimal?> MonthlyContribution { get; set; } =
        new OptionalField<decimal?>();
    public OptionalField<string?> PayoffStrategy { get; set; } = new OptionalField<string?>();
}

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
    IEnumerable<IAccountResponse> Accounts { get; }
    Guid UserID { get; }
    string? PayoffStrategy { get; }
    GoalPayoffPlanResponse? PayoffPlan { get; }
}

public static class GoalPayoffPlanStatus
{
    public const string PaidOff = "paid_off";
    public const string NeverPaidOff = "never_paid_off";
}

/// <summary>
/// One debt in a payoff plan.
/// </summary>
public record GoalPayoffDebtResponse(
    Guid AccountID,
    string Name,
    decimal Balance,
    decimal InterestRate,
    decimal? UsualPayment,
    DateOnly? PayoffDate
);

public record GoalPayoffBalanceResponse(DateOnly Date, decimal Balance);

/// <param name="UsualMonthlyPayment">What has typically been paid on these debts.</param>
/// <param name="IsRough">True if the split between debts is not yet based on history.</param>
/// <param name="OtherStrategyTotalInterest">Interest paid if the other strategy were used.</param>
/// <param name="Debts">Debts in the order they are targeted.</param>
/// <param name="Balances">Total owed at the end of each month, starting with today.</param>
public record GoalPayoffPlanResponse(
    string Status,
    decimal MonthlyPayment,
    decimal? UsualMonthlyPayment,
    bool IsRough,
    DateOnly? PayoffDate,
    int Months,
    decimal TotalInterest,
    decimal? OtherStrategyTotalInterest,
    IReadOnlyList<GoalPayoffDebtResponse> Debts,
    IReadOnlyList<GoalPayoffBalanceResponse> Balances
);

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
    public IEnumerable<IAccountResponse> Accounts { get; set; } = [];
    public Guid UserID { get; set; } = Guid.NewGuid();
    public string? PayoffStrategy { get; set; } = null;
    public GoalPayoffPlanResponse? PayoffPlan { get; set; } = null;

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
        Accounts = goal.Accounts.Select(a => new AccountResponse(a, asOfDate));
        UserID = goal.UserID;
        PayoffStrategy = goal.PayoffStrategy;
    }
}
