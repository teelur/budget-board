using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public partial class RecurringRuleService
{
    private const int MatchDateWindowDays = 5;
    private static readonly decimal MatchAmountTolerance = 0.2M;

    // Edited transactions older than this only match when every field agrees, so changing past
    // transactions does not rewrite a rule's history.
    private const int EditedTransactionMatchDays = 45;
    private const int MaximumGracePeriodDays = 60;

    private static void LinkClearMatches(IEnumerable<RecurringMatch> matches)
    {
        foreach (var match in matches.Where(match => match.IsClear))
        {
            ApplyMatch(match);
        }
    }

    public Task MatchTransactionAsync(Guid userGuid, Transaction transaction) =>
        MatchTransactionAsync(userGuid, transaction, true);

    public Task MatchUpdatedTransactionAsync(
        Guid userGuid,
        Transaction transaction,
        bool detailsChanged
    ) =>
        MatchTransactionAsync(
            userGuid,
            transaction,
            detailsChanged
                && transaction.Date.DayNumber
                    >= nowProvider.Today.DayNumber - EditedTransactionMatchDays
        );

    private async Task MatchTransactionAsync(
        Guid userGuid,
        Transaction transaction,
        bool allowFlexibleMatch
    )
    {
        // A flexible match can still be corrected once the transaction's details are filled in.
        if (
            (
                transaction.RecurringRuleID.HasValue
                && transaction.RecurringLinkSource != RecurringLinkSource.Flexible
            ) || transaction.IsDeleted()
        )
        {
            return;
        }

        var rules = (
            await userDataContext
                .RecurringRules.Include(rule => rule.Transactions)
                .Include(rule => rule.Exclusions)
                .Where(rule =>
                    rule.UserID == userGuid
                    && rule.IsActive
                    && rule.AccountID == transaction.AccountID
                )
                .AsSplitQuery()
                .ToListAsync()
        )
            .Where(rule =>
                RecurringTransactionMatcher.CanTrack(rule, transaction)
                && rule.Exclusions.All(exclusion => exclusion.TransactionID != transaction.ID)
            )
            .ToList();

        var strictMatches = rules
            .Where(rule => IsTransactionMatch(GetStrictView(rule), transaction, responseLocalizer))
            .ToList();
        if (strictMatches.Count == 1)
        {
            var rule = strictMatches[0];
            ReleaseFlexibleMatch(rule, transaction);
            SetRule(transaction, rule, RecurringLinkSource.Strict);
            return;
        }

        if (transaction.RecurringRuleID.HasValue)
        {
            return;
        }

        var match = allowFlexibleMatch
            ? await FindFlexibleMatchAsync(
                transaction,
                strictMatches.Count > 1 ? strictMatches : rules
            )
            : null;
        if (match is not null)
        {
            ApplyMatch(match);
        }
        else if (strictMatches.Count > 1)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["RecurringRuleAmbiguousMatchLog", transaction.ID]
            );
        }
    }

    public async Task<IReadOnlyList<RecurringRuleMatchResponse>> ReadMatchesAsync(
        Guid userGuid,
        Guid recurringRuleID
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var rule = GetRecurringRuleById(userData, recurringRuleID);

        return [.. FindMatches(userData, rule).Select(CreateMatchResponse)];
    }

    private static RecurringRuleMatchResponse CreateMatchResponse(RecurringMatch match) =>
        new()
        {
            TransactionID = match.Transaction.ID,
            Date = match.Transaction.Date,
            DueDate = match.DueDate,
            Amount = match.Transaction.Amount,
            MerchantName = match.Transaction.MerchantName,
            IsClearMatch = match.IsClear,
            Reason = match.Reason.ToString(),
        };

    public async Task ExcludeTransactionsAsync(
        Guid userGuid,
        Guid recurringRuleID,
        IEnumerable<Guid> transactionIDs
    )
    {
        var ids = transactionIDs.Distinct().ToList();
        var userData = await GetCurrentUserAsync(userGuid, transactionIds: ids);
        var rule = GetRecurringRuleById(userData, recurringRuleID);
        var transactions = ids.Select(transactionID => GetTransactionById(userData, transactionID))
            .ToList();
        if (transactions.Any(transaction => transaction.AccountID != rule.AccountID))
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleAccountMismatchError"]
            );
        }
        if (transactions.Any(transaction => transaction.RecurringRuleID == rule.ID))
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionAlreadyRecurringError"]
            );
        }

        foreach (var transaction in transactions)
        {
            AddExclusion(rule, transaction);
        }

        await userDataContext.SaveChangesAsync();
    }

    public async Task AssignTransactionsAsync(
        Guid userGuid,
        Guid recurringRuleID,
        IEnumerable<Guid> transactionIDs
    )
    {
        var ids = transactionIDs.Distinct().ToList();
        var userData = await GetCurrentUserAsync(userGuid, transactionIds: ids);
        var rule =
            userData.RecurringRules.FirstOrDefault(r => r.ID == recurringRuleID)
            ?? throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleNotFoundError"]
            );

        var transactions = ids.Select(transactionID => GetTransactionById(userData, transactionID))
            .ToList();

        foreach (var transaction in transactions)
        {
            if (transaction.AccountID != rule.AccountID)
            {
                throw new BudgetBoardServiceException(
                    responseLocalizer["RecurringRuleAccountMismatchError"]
                );
            }
            if (transaction.RecurringRuleID is Guid assignedRuleID && assignedRuleID != rule.ID)
            {
                throw new BudgetBoardServiceException(
                    responseLocalizer["TransactionAlreadyRecurringError"]
                );
            }
        }

        foreach (var transaction in transactions)
        {
            if (
                transaction.RecurringRuleID != rule.ID
                || transaction.RecurringLinkSource == RecurringLinkSource.Flexible
            )
            {
                SetRule(transaction, rule, RecurringLinkSource.Manual);
            }
        }
        var assignedIDs = transactions.Select(transaction => transaction.ID).ToHashSet();
        userDataContext.RecurringRuleExclusions.RemoveRange(
            rule.Exclusions.Where(exclusion => assignedIDs.Contains(exclusion.TransactionID))
        );

        await userDataContext.SaveChangesAsync();
    }

    public async Task UnassignTransactionAsync(Guid userGuid, Guid transactionID)
    {
        var userData = await GetCurrentUserAsync(userGuid, transactionIds: [transactionID]);
        var transaction = GetTransactionById(userData, transactionID);

        if (
            userData.RecurringRules.FirstOrDefault(rule => rule.ID == transaction.RecurringRuleID)
            is RecurringRule rule
        )
        {
            AddExclusion(rule, transaction);
        }
        ClearRule(transaction);

        await userDataContext.SaveChangesAsync();
    }

    private async Task<RecurringMatch?> FindFlexibleMatchAsync(
        Transaction transaction,
        IReadOnlyCollection<RecurringRule> rules
    )
    {
        // Most transactions share a merchant with no rule, so check that before reading history.
        if (!rules.Any(rule => RecurringTransactionMatcher.CouldMatchMerchant(rule, transaction)))
        {
            return null;
        }

        var start = DateOnly.FromDayNumber(Math.Max(0, transaction.Date.DayNumber - 450));
        var end = DateOnly.FromDayNumber(
            Math.Min(DateOnly.MaxValue.DayNumber, transaction.Date.DayNumber + 100)
        );
        await userDataContext
            .Transactions.NotDeleted()
            .Where(other =>
                other.AccountID == transaction.AccountID && other.Date >= start && other.Date <= end
            )
            .LoadAsync();

        // Local also includes transactions from the same import that are not saved yet.
        var accountTransactions = userDataContext
            .Transactions.Local.Where(other =>
                other.AccountID == transaction.AccountID && other.Date >= start && other.Date <= end
            )
            .ToList();
        return matcher.FindBestRule(transaction, rules, accountTransactions);
    }

    /// <param name="dueDates">Only looks for transactions near these due dates, if specified.</param>
    private IReadOnlyList<RecurringMatch> FindMatches(
        ApplicationUser userData,
        RecurringRule rule,
        IReadOnlyCollection<DateOnly>? dueDates = null
    )
    {
        if (!rule.IsActive)
        {
            return [];
        }

        var accountTransactions = userData
            .Accounts.First(account => account.ID == rule.AccountID)
            .Transactions.ToList();
        return matcher.FindTransactions(
            rule,
            [.. userData.RecurringRules.Where(other => other.AccountID == rule.AccountID)],
            [
                .. accountTransactions.Where(transaction =>
                    transaction.RecurringRule is null
                    && transaction.RecurringRuleID is null
                    && RecurringTransactionMatcher.CanTrack(rule, transaction)
                    && (dueDates is null || IsNearAny(transaction.Date, dueDates))
                ),
            ],
            accountTransactions
        );
    }

    private static bool IsNearAny(DateOnly date, IEnumerable<DateOnly> dueDates) =>
        dueDates.Any(dueDate =>
            Math.Abs(date.DayNumber - dueDate.DayNumber)
            <= RecurringTransactionMatcher.MaximumWindowDays
        );

    private static void ApplyMatch(RecurringMatch match)
    {
        if (match.Replaces is not null)
        {
            ClearRule(match.Replaces);
        }
        SetRule(match.Transaction, match.Rule, RecurringLinkSource.Flexible);
    }

    /// <summary>
    /// Releases the flexible match, if any, that holds the due date a strict match pays.
    /// </summary>
    private void ReleaseFlexibleMatch(RecurringRule rule, Transaction transaction)
    {
        var dueDate = GetPairedOccurrences(
            GetStrictView(rule),
            responseLocalizer,
            transaction.Date.AddDays(-MatchDateWindowDays),
            transaction.Date.AddDays(MatchDateWindowDays),
            transaction
        )[transaction];
        var flexibleMatches = matcher.PairAssignedTransactions(
            rule,
            rule.Transactions.Where(other =>
                other != transaction && other.RecurringLinkSource == RecurringLinkSource.Flexible
            ),
            dueDate,
            dueDate
        );
        if (flexibleMatches.TryGetValue(dueDate, out var replaced))
        {
            ClearRule(replaced);
        }
    }

    private static void SetRule(
        Transaction transaction,
        RecurringRule rule,
        RecurringLinkSource source
    )
    {
        transaction.RecurringRuleID = rule.ID;
        transaction.RecurringRule = rule;
        transaction.RecurringLinkSource = source;
    }

    private static void ClearRule(Transaction transaction)
    {
        transaction.RecurringRuleID = null;
        transaction.RecurringRule = null;
        transaction.RecurringLinkSource = null;
    }

    private static void AddExclusion(RecurringRule rule, Transaction transaction)
    {
        if (rule.Exclusions.All(exclusion => exclusion.TransactionID != transaction.ID))
        {
            rule.Exclusions.Add(
                new RecurringRuleExclusion
                {
                    RecurringRuleID = rule.ID,
                    TransactionID = transaction.ID,
                }
            );
        }
    }

    /// <summary>
    /// The rule as the strict check sees it. Flexible matches are left out so that they can never
    /// prevent a transaction from matching strictly.
    /// </summary>
    private static RecurringRule GetStrictView(RecurringRule rule) =>
        rule.Transactions.All(transaction =>
            transaction.RecurringLinkSource != RecurringLinkSource.Flexible
        )
            ? rule
            : new RecurringRule
            {
                ID = rule.ID,
                UserID = rule.UserID,
                AccountID = rule.AccountID,
                MerchantName = rule.MerchantName,
                Category = rule.Category,
                Subcategory = rule.Subcategory,
                Cadence = rule.Cadence,
                StartDate = rule.StartDate,
                EndDate = rule.EndDate,
                IsActive = rule.IsActive,
                AmountMode = rule.AmountMode,
                Amount = rule.Amount,
                GracePeriodDays = rule.GracePeriodDays,
                Transactions =
                [
                    .. rule.Transactions.Where(transaction =>
                        transaction.RecurringLinkSource != RecurringLinkSource.Flexible
                    ),
                ],
            };
}
