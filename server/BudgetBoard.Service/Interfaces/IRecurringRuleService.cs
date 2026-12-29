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
    /// Shows which past transactions a rule would match and what it would expect next. Nothing is
    /// saved, and entities the context tracked before are no longer tracked.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="request">The rule as it would be saved.</param>
    Task<RecurringRulePreviewResponse> PreviewRecurringRuleAsync(
        Guid userGuid,
        RecurringRulePreviewRequest request
    );

    /// <summary>
    /// Retrieves forecast occurrences for the specified month. The current month includes unpaid
    /// payments that are due or late. Transfers are left out.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="month">The month for which to retrieve forecast occurrences.</param>
    /// <returns>A collection of forecast occurrences.</returns>
    Task<IReadOnlyList<RecurringForecastOccurrenceResponse>> ReadForecastAsync(
        Guid userGuid,
        DateOnly month
    );

    /// <summary>
    /// Retrieves the payments, transfers included, that are due between two dates and are still
    /// expected.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="start">The first due date to include.</param>
    /// <param name="end">The last due date to include.</param>
    /// <returns>The expected payments, ordered by due date.</returns>
    Task<IReadOnlyList<RecurringForecastOccurrenceResponse>> ReadExpectedPaymentsAsync(
        Guid userGuid,
        DateOnly start,
        DateOnly end
    );

    /// <summary>
    /// Retrieves the payments of a month in every status, transfers included.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="month">
    /// Any date in the month whose due dates to retrieve. Without it, the current month is used, and
    /// payments from the previous month are included if they are still unpaid, or were paid this month.
    /// </param>
    /// <returns>The payments, ordered by due date.</returns>
    Task<IReadOnlyList<RecurringMonthPaymentResponse>> ReadMonthPaymentsAsync(
        Guid userGuid,
        DateOnly? month = null
    );

    /// <summary>
    /// Retrieves the transactions that would pay a recurring rule's payment if they were assigned
    /// to the rule, the most likely first.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="recurringRuleID">The unique identifier of the recurring rule.</param>
    /// <param name="dueDate">The due date of the payment.</param>
    /// <returns>The unassigned transactions.</returns>
    Task<IReadOnlyList<RecurringRuleTransactionResponse>> ReadPaymentCandidatesAsync(
        Guid userGuid,
        Guid recurringRuleID,
        DateOnly dueDate
    );

    /// <summary>
    /// Retrieves the transactions assigned to a recurring rule.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="recurringRuleID">The unique identifier of the recurring rule.</param>
    /// <returns>The transactions, newest first.</returns>
    Task<IReadOnlyList<RecurringRuleTransactionResponse>> ReadTransactionsAsync(
        Guid userGuid,
        Guid recurringRuleID
    );

    /// <summary>
    /// Records that a recurring rule's payment on one due date will not happen.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="recurringRuleID">The unique identifier of the recurring rule.</param>
    /// <param name="dueDate">The due date of the payment.</param>
    Task SkipPaymentAsync(Guid userGuid, Guid recurringRuleID, DateOnly dueDate);

    /// <summary>
    /// Expects a skipped payment again.
    /// </summary>
    /// <param name="userGuid">The unique identifier of the user.</param>
    /// <param name="recurringRuleID">The unique identifier of the recurring rule.</param>
    /// <param name="dueDate">The due date of the payment.</param>
    Task UndoSkipPaymentAsync(Guid userGuid, Guid recurringRuleID, DateOnly dueDate);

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
