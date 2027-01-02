using System.Data;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.Service;

public partial class TransactionService
{
    /// <inheritdoc />
    public async Task<string> AutoCategorizeTransactionsAsync(Guid userGuid)
    {
        var predictions =
            await automaticTransactionCategorizerService.PredictUncategorizedTransactionsAsync(
                userGuid
            );

        var categorizedCount =
            predictions.Updates.Count > 0
                ? await ApplyPredictionsAsync(userGuid, predictions.Updates)
                : 0;

        return responseLocalizer[
            "AutoCategorizerRunSummary",
            categorizedCount,
            predictions.UncategorizedCount
        ];
    }

    /// <summary>
    /// Saves predictions for the transactions that are still eligible, since they may have
    /// changed while the predictions were being made.
    /// </summary>
    /// <returns>The number of transactions categorized.</returns>
    private async Task<int> ApplyPredictionsAsync(
        Guid userGuid,
        IReadOnlyList<ITransactionUpdateRequest> predictions
    )
    {
        // Owned out here so that notifications are sent after the database transaction commits.
        await using var notificationScope = await notificationActivityService.BeginAsync(userGuid);

        if (!userDataContext.Database.IsNpgsql())
        {
            return await ApplyAsync();
        }

        var categorizedCount = 0;
        await new SingleAttemptExecutionStrategy(userDataContext).ExecuteAsync(async () =>
        {
            // A change committed by someone else after the eligibility check fails the save
            // instead of being overwritten.
            await using var databaseTransaction =
                await userDataContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
            categorizedCount = await ApplyAsync();
            await databaseTransaction.CommitAsync();
        });
        return categorizedCount;

        async Task<int> ApplyAsync()
        {
            // Reload rather than reuse the entities read before predicting.
            userDataContext.ChangeTracker.Clear();

            var predictedIds = predictions.Select(p => p.ID).ToList();
            var eligibleIds = (
                await userDataContext
                    .Transactions.AsNoTracking()
                    .Where(t =>
                        predictedIds.Contains(t.ID)
                        && t.Deleted == null
                        && (t.Category == null || t.Category == "")
                        && t.Account!.UserID == userGuid
                        && t.Account.Deleted == null
                        && !t.Account.HideTransactions
                        && !t.Account.HideAccount
                    )
                    .Select(t => t.ID)
                    .ToListAsync()
            ).ToHashSet();

            var updates = predictions.Where(p => eligibleIds.Contains(p.ID)).ToList();
            if (updates.Count > 0)
            {
                await UpdateTransactionsAsync(userGuid, updates);
            }
            return updates.Count;
        }
    }
}
