using BudgetBoard.Database.Data;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.Service.Helpers;

/// <summary>
/// Balances are changed by reading them, adding an amount and saving the result, so two changes
/// made at once would lose one. This makes a user's balance changes happen one at a time, across
/// every running server.
/// </summary>
internal static class BalanceLock
{
    /// <summary>
    /// Runs an operation in a database transaction while holding the user's balance lock. The
    /// operation must load the balances it changes itself, so that it sees the latest ones.
    /// </summary>
    /// <remarks>
    /// When already inside a transaction, the operation joins it and the lock is held until that
    /// transaction ends. Other database providers have no such lock and only run the operation.
    /// </remarks>
    internal static async Task<T> RunAsync<T>(
        UserDataContext context,
        Guid userId,
        Func<Task<T>> operation
    )
    {
        if (!context.Database.IsNpgsql())
        {
            return await operation();
        }

        if (context.Database.CurrentTransaction is not null)
        {
            await LockAsync();
            return await operation();
        }

        return await new SingleAttemptExecutionStrategy(context).ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            await LockAsync();
            var result = await operation();
            await transaction.CommitAsync();
            return result;
        });

        Task LockAsync()
        {
            var lockKey = $"balances:{userId:D}";
            return context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))"
            );
        }
    }

    /// <inheritdoc cref="RunAsync{T}"/>
    internal static Task RunAsync(UserDataContext context, Guid userId, Func<Task> operation) =>
        RunAsync(
            context,
            userId,
            async () =>
            {
                await operation();
                return true;
            }
        );
}
