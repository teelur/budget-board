using BudgetBoard.Database.Models;

namespace BudgetBoard.Service.Interfaces;

public interface INotificationActivityScope : IAsyncDisposable
{
    /// <summary>
    /// Records where the budgets stand now, so that changes made before the notifications are sent
    /// are not attributed to this activity.
    /// </summary>
    Task CaptureOutcomeAsync();

    Task CompleteAsync();
}

public interface INotificationActivityService
{
    Task<INotificationActivityScope> BeginAsync(Guid userId);

    Task TrackBudgetMonthAsync(Guid userId, DateOnly transactionDate);

    Task TrackTransactionCreatedAsync(Guid userId, Transaction transaction);
}
