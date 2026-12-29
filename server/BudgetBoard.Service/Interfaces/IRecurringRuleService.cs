using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;

namespace BudgetBoard.Service.Interfaces;

/// <summary>
/// Service for managing recurring transaction rules.
/// </summary>
public interface IRecurringRuleService
{
    /// <summary>
    /// Creates a recurring rule for the specified user.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="request">The recurring rule creation details.</param>
    /// <param name="transactionIDs">Optional. The unique identifiers of transactions to associate with the rule.</param>
    Task CreateRecurringRuleAsync(
        Guid userGuid,
        IRecurringRuleRequest request,
        IEnumerable<Guid>? transactionIDs = null
    );

    /// <summary>
    /// Retrieves the recurring rules for the specified user.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <returns>A collection of recurring rule details.</returns>
    Task<IReadOnlyList<IRecurringRuleResponse>> ReadRecurringRulesAsync(Guid userGuid);

    /// <summary>
    /// Updates an existing recurring rule.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="request">The recurring rule update details.</param>
    Task UpdateRecurringRuleAsync(Guid userGuid, IRecurringRuleUpdateRequest request);

    /// <summary>
    /// Deletes a recurring rule.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="recurringRuleID">The unique identifier of the recurring rule to delete.</param>
    Task DeleteRecurringRuleAsync(Guid userGuid, Guid recurringRuleID);

    /// <summary>
    /// Retrieves forecast occurrences for the specified month.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="month">The month for which to retrieve forecast occurrences.</param>
    /// <returns>A collection of forecast occurrences.</returns>
    Task<IReadOnlyList<RecurringForecastOccurrenceResponse>> ReadForecastAsync(
        Guid userGuid,
        DateOnly month
    );

    /// <summary>
    /// Attempts to associate a transaction with its unambiguous matching recurring rule.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="transaction">The transaction to match.</param>
    Task MatchTransactionAsync(Guid userGuid, Transaction transaction);

    /// <summary>
    /// Attempts to associate an edited transaction with a recurring rule. Older transactions and
    /// edits that change nothing relevant only match when every field agrees, so past transactions
    /// are not associated with a rule unexpectedly.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="transaction">The transaction to match.</param>
    /// <param name="detailsChanged">Whether the merchant, category, amount or date changed.</param>
    Task MatchUpdatedTransactionAsync(Guid userGuid, Transaction transaction, bool detailsChanged);

    /// <summary>
    /// Finds unassigned transactions that match, or might match, a recurring rule. Nothing is
    /// changed.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="recurringRuleID">The unique identifier of the recurring rule.</param>
    /// <returns>The possible matches, newest first.</returns>
    Task<IReadOnlyList<RecurringRuleMatchResponse>> ReadMatchesAsync(
        Guid userGuid,
        Guid recurringRuleID
    );

    /// <summary>
    /// Records that transactions do not belong to a recurring rule, so they are not suggested or
    /// associated automatically.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="recurringRuleID">The unique identifier of the recurring rule.</param>
    /// <param name="transactionIDs">The unique identifiers of the transactions.</param>
    Task ExcludeTransactionsAsync(
        Guid userGuid,
        Guid recurringRuleID,
        IEnumerable<Guid> transactionIDs
    );

    /// <summary>
    /// Assigns one or more transactions to a recurring rule.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="recurringRuleID">The unique identifier of the recurring rule.</param>
    /// <param name="transactionIDs">The unique identifiers of the transactions.</param>
    Task AssignTransactionsAsync(
        Guid userGuid,
        Guid recurringRuleID,
        IEnumerable<Guid> transactionIDs
    );

    /// <summary>
    /// Removes the recurring rule assignment from a transaction and remembers the choice.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="transactionID">The unique identifier of the transaction.</param>
    Task UnassignTransactionAsync(Guid userGuid, Guid transactionID);
}
