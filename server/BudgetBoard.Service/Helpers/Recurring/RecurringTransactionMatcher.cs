using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.Service.Helpers;

internal enum RecurringMatchReason
{
    /// <summary>
    /// The transaction clearly belongs to the rule.
    /// </summary>
    Clear,

    /// <summary>
    /// The transaction is further from its due date than usual.
    /// </summary>
    DifferentDate,

    /// <summary>
    /// The amount is far from what the rule expects.
    /// </summary>
    UnusualAmount,

    /// <summary>
    /// The merchant name is close, but not the same.
    /// </summary>
    SimilarMerchant,

    /// <summary>
    /// The rule has no merchant, and the category and amount agree.
    /// </summary>
    AnyMerchant,

    /// <summary>
    /// Another transaction or rule fits about as well.
    /// </summary>
    Ambiguous,
}

/// <param name="Score">How far the transaction is from what the rule expects. Lower is better.</param>
/// <param name="Replaces">A weaker flexible association for the same due date, if any.</param>
internal sealed record RecurringMatch(
    RecurringRule Rule,
    Transaction Transaction,
    DateOnly DueDate,
    RecurringMatchReason Reason,
    double Score,
    bool CategoryMatches,
    Transaction? Replaces
)
{
    public bool IsClear => Reason == RecurringMatchReason.Clear;
}

/// <summary>
/// Matches transactions to recurring rules by merchant, direction and rough date. The amount helps
/// choose between candidates, but a different amount alone does not rule out a clear match.
/// </summary>
/// <remarks>
/// This runs only for transactions the strict check in <see cref="RecurringRuleService"/> leaves
/// unassigned.
/// </remarks>
internal sealed class RecurringTransactionMatcher(
    Func<RecurringRule, decimal> getExpectedAmount,
    IStringLocalizer<ResponseStrings> responseLocalizer
)
{
    /// <summary>
    /// The furthest a transaction can be from the due date it pays.
    /// </summary>
    public const int MaximumWindowDays = 45;

    private const double UsualAmountDifference = 0.2;
    private const double MaximumFixedAmountDifference = 0.5;
    private const double MaximumAmountRatio = 5;
    private const int MinimumAmountHistory = 3;
    private const int MaximumAmountHistory = 6;

    // Scores closer than this are too similar to choose between automatically.
    private const double ScoreMargin = 0.1;

    /// <param name="ClearLate">Like <paramref name="Clear"/>, for a payment after its due date.</param>
    private readonly record struct MatchWindow(double GapDays, int Clear, int ClearLate, int Review)
    {
        public bool IsClear(DateOnly dueDate, DateOnly date)
        {
            var daysLate = date.DayNumber - dueDate.DayNumber;
            return daysLate >= -Clear && daysLate <= ClearLate;
        }
    }

    /// <summary>
    /// Finds the one rule a transaction clearly belongs to.
    /// </summary>
    /// <param name="accountTransactions">Transactions in the same account, used to spot merchants with unrelated purchases.</param>
    public RecurringMatch? FindBestRule(
        Transaction transaction,
        IEnumerable<RecurringRule> rules,
        IReadOnlyCollection<Transaction> accountTransactions
    )
    {
        var matches = rules
            .Select(rule => Evaluate(rule, transaction, accountTransactions))
            .OfType<RecurringMatch>()
            .Where(match => match.IsClear)
            .ToList();
        if (matches.Count == 0)
        {
            return null;
        }

        var bestScore = matches.Min(match => match.Score);
        var closest = matches.Where(match => match.Score < bestScore + ScoreMargin).ToList();
        if (closest.Count == 1)
        {
            return closest[0];
        }

        var sameCategory = closest.Where(match => match.CategoryMatches).ToList();
        return sameCategory.Count == 1 ? sameCategory[0] : null;
    }

    /// <summary>
    /// Finds unassigned transactions that match, or might match, a rule.
    /// </summary>
    /// <param name="rules">Every rule that could compete for the same transactions.</param>
    public IReadOnlyList<RecurringMatch> FindTransactions(
        RecurringRule rule,
        IReadOnlyCollection<RecurringRule> rules,
        IReadOnlyCollection<Transaction> candidates,
        IReadOnlyCollection<Transaction> accountTransactions
    )
    {
        var results = new List<RecurringMatch>();
        var clearMatches = new List<RecurringMatch>();
        foreach (var candidate in candidates)
        {
            var match = Evaluate(rule, candidate, accountTransactions);
            if (match is null)
            {
                continue;
            }
            if (!match.IsClear)
            {
                results.Add(match);
                continue;
            }

            var bestMatch = FindBestRule(candidate, rules, accountTransactions);
            if (bestMatch is null)
            {
                results.Add(match with { Reason = RecurringMatchReason.Ambiguous });
            }
            else if (bestMatch.Rule == rule)
            {
                clearMatches.Add(match);
            }
        }

        foreach (var group in clearMatches.GroupBy(match => match.DueDate))
        {
            var ordered = group.OrderBy(match => match.Score).ToList();
            var hasWinner =
                ordered.Count == 1 || ordered[1].Score - ordered[0].Score >= ScoreMargin;
            results.AddRange(
                ordered.Select(
                    (match, index) =>
                        hasWinner && index == 0
                            ? match
                            : match with
                            {
                                Reason = RecurringMatchReason.Ambiguous,
                            }
                )
            );
        }

        return [.. results.OrderByDescending(match => match.Transaction.Date)];
    }

    /// <summary>
    /// Pairs a rule's assigned transactions with the due dates they pay.
    /// </summary>
    public IReadOnlyDictionary<DateOnly, Transaction> PairAssignedTransactions(
        RecurringRule rule,
        IEnumerable<Transaction> transactions,
        DateOnly rangeStart,
        DateOnly rangeEnd,
        IEnumerable<DateOnly>? paidDates = null
    )
    {
        var window = GetWindow(rule);
        var dueDates = RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                RecurringRuleOccurrenceCalculator.AddDays(rangeStart, -MaximumWindowDays),
                RecurringRuleOccurrenceCalculator.AddDays(rangeEnd, MaximumWindowDays),
                responseLocalizer
            )
            .Except(paidDates ?? [])
            .ToHashSet();
        var lateLimit = Math.Max(
            window.Review,
            Math.Min((int)(window.GapDays / 2), MaximumWindowDays)
        );

        // A late payment can be further out than an early one: an early payment that far ahead is
        // more likely to be something else.
        var pairs = new Dictionary<DateOnly, Transaction>();
        var pairedTransactions = new HashSet<Transaction>();
        var edges = transactions
            .Where(transaction => transaction.Deleted is null)
            .SelectMany(transaction =>
                dueDates
                    .Select(dueDate =>
                        (
                            Transaction: transaction,
                            DueDate: dueDate,
                            DaysLate: transaction.Date.DayNumber - dueDate.DayNumber
                        )
                    )
                    .Where(edge => edge.DaysLate >= -window.Review && edge.DaysLate <= lateLimit)
            )
            .OrderBy(edge => Math.Abs(edge.DaysLate))
            .ThenBy(edge => edge.DueDate);
        foreach (var (transaction, dueDate, _) in edges)
        {
            if (!pairs.ContainsKey(dueDate) && pairedTransactions.Add(transaction))
            {
                pairs.Add(dueDate, transaction);
            }
        }

        return pairs;
    }

    /// <summary>
    /// Whether a transaction's merchant could belong to the rule, without checking anything else.
    /// </summary>
    public static bool CouldMatchMerchant(RecurringRule rule, Transaction transaction) =>
        GetMerchantMatch(rule, transaction, out _) != RecurringMerchantMatch.None;

    /// <summary>
    /// Whether a rule may track a transaction at all. Transfers and other transactions left out of
    /// budgets only belong to rules that are left out as well, and the other way around.
    /// Uncategorized transactions can belong to either.
    /// </summary>
    public static bool CanTrack(RecurringRule rule, Transaction transaction) =>
        transaction.Deleted is null
        && (
            string.IsNullOrWhiteSpace(transaction.Category)
            || IsOutsideBudgets(transaction.Category) == IsOutsideBudgets(rule.Category)
        );

    /// <summary>
    /// Whether a category, such as transfers, is left out of budget and trend totals.
    /// </summary>
    public static bool IsOutsideBudgets(string? category) =>
        string.Equals(
            category,
            TransactionCategoriesConstants.TransferCategory,
            StringComparison.OrdinalIgnoreCase
        )
        || string.Equals(
            category,
            TransactionCategoriesConstants.HideFromBudgetsCategory,
            StringComparison.OrdinalIgnoreCase
        );

    /// <summary>
    /// Gets how many days after its due date a payment can still arrive on time.
    /// </summary>
    public int GetOnTimeDays(RecurringRule rule) => rule.GracePeriodDays ?? GetWindow(rule).Clear;

    private RecurringMatch? Evaluate(
        RecurringRule rule,
        Transaction transaction,
        IReadOnlyCollection<Transaction> accountTransactions
    )
    {
        var expectedAmount = getExpectedAmount(rule);
        if (
            !rule.IsActive
            || rule.AccountID != transaction.AccountID
            || !CanTrack(rule, transaction)
            || Math.Sign(expectedAmount) != Math.Sign(transaction.Amount)
            || expectedAmount == 0
            || rule.Exclusions.Any(exclusion => exclusion.TransactionID == transaction.ID)
        )
        {
            return null;
        }

        var isAnyMerchant = !HasMerchant(rule);
        var merchantMatch = GetMerchantMatch(rule, transaction, out var specificity);
        var categoryMatches = CategoryMatches(rule, transaction);
        if (isAnyMerchant ? !categoryMatches : merchantMatch == RecurringMerchantMatch.None)
        {
            return null;
        }

        MatchWindow window;
        try
        {
            window = GetWindow(rule);
        }
        catch (RecurringCadenceValidationException)
        {
            // A rule with an unreadable cadence must not stop other rules from matching.
            return null;
        }

        var (dueDate, score, replaces) = FindOpenDueDate(
            rule,
            transaction,
            expectedAmount,
            window,
            specificity
        );
        if (dueDate is null)
        {
            return null;
        }

        var reason = GetReason(
            rule,
            transaction,
            dueDate.Value,
            window,
            merchantMatch,
            accountTransactions
        );
        return reason is null
            ? null
            : new RecurringMatch(
                rule,
                transaction,
                dueDate.Value,
                reason.Value,
                score,
                categoryMatches,
                replaces
            );
    }

    /// <summary>
    /// Finds the nearest due date the transaction can pay: one with no payment yet, or one whose
    /// flexible match this transaction beats by a clear margin, in which case that is replaced.
    /// </summary>
    private (DateOnly? DueDate, double Score, Transaction? Replaces) FindOpenDueDate(
        RecurringRule rule,
        Transaction transaction,
        decimal expectedAmount,
        MatchWindow window,
        double specificity
    )
    {
        var assignedByDueDate = PairAssignedTransactions(
            rule,
            rule.Transactions.Where(assigned => assigned != transaction),
            transaction.Date,
            transaction.Date
        );
        var candidates = RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                RecurringRuleOccurrenceCalculator.AddDays(
                    transaction.Date,
                    -Math.Max(window.Review, window.ClearLate)
                ),
                RecurringRuleOccurrenceCalculator.AddDays(transaction.Date, window.Review),
                responseLocalizer
            )
            .OrderBy(date => Math.Abs(date.DayNumber - transaction.Date.DayNumber));

        foreach (var candidate in candidates)
        {
            var score = GetScore(expectedAmount, transaction, candidate, window, specificity);
            if (!assignedByDueDate.TryGetValue(candidate, out var assigned))
            {
                return (candidate, score, null);
            }
            if (assigned.RecurringLinkSource == RecurringLinkSource.Flexible)
            {
                GetMerchantMatch(rule, assigned, out var assignedSpecificity);
                var assignedScore = GetScore(
                    expectedAmount,
                    assigned,
                    candidate,
                    window,
                    assignedSpecificity
                );
                if (assignedScore - score >= ScoreMargin)
                {
                    return (candidate, score, assigned);
                }
            }
        }

        return (null, 0, null);
    }

    private RecurringMatchReason? GetReason(
        RecurringRule rule,
        Transaction transaction,
        DateOnly date,
        MatchWindow window,
        RecurringMerchantMatch merchantMatch,
        IReadOnlyCollection<Transaction> accountTransactions
    )
    {
        var expectedAmount = getExpectedAmount(rule);
        var isInClearWindow = window.IsClear(date, transaction.Date);
        var isUsualAmount = IsUsualAmount(rule, expectedAmount, transaction.Amount);

        if (!HasMerchant(rule))
        {
            return isUsualAmount && isInClearWindow ? RecurringMatchReason.AnyMerchant : null;
        }
        if (merchantMatch == RecurringMerchantMatch.Similar)
        {
            return isUsualAmount ? RecurringMatchReason.SimilarMerchant : null;
        }
        if (!isUsualAmount)
        {
            if (
                merchantMatch == RecurringMerchantMatch.Generic
                || HasUnrelatedTransactions(rule, transaction, date, window, accountTransactions)
            )
            {
                return null;
            }
            if (!IsPlausibleAmount(rule, expectedAmount, transaction.Amount))
            {
                return RecurringMatchReason.UnusualAmount;
            }
        }

        return isInClearWindow ? RecurringMatchReason.Clear : RecurringMatchReason.DifferentDate;
    }

    /// <summary>
    /// Whether the merchant also has transactions that the rule does not explain, such as everyday
    /// purchases at a store that charges a yearly membership.
    /// </summary>
    private bool HasUnrelatedTransactions(
        RecurringRule rule,
        Transaction transaction,
        DateOnly dueDate,
        MatchWindow window,
        IReadOnlyCollection<Transaction> accountTransactions
    )
    {
        var historyDays = (int)Math.Clamp(window.GapDays * 3, 60, 365);
        var historyStart = RecurringRuleOccurrenceCalculator.AddDays(dueDate, -historyDays);
        var ruleStart = RecurringRuleOccurrenceCalculator.AddDays(rule.StartDate, -window.Review);
        if (historyStart < ruleStart)
        {
            historyStart = ruleStart;
        }
        var historyEnd = RecurringRuleOccurrenceCalculator.AddDays(dueDate, window.Review);

        // Each due date can explain one unassigned transaction. The current one explains the
        // transaction being matched.
        var unexplainedDueDates = RecurringRuleOccurrenceCalculator
            .GetOccurrences(
                rule,
                RecurringRuleOccurrenceCalculator.AddDays(historyStart, -window.ClearLate),
                RecurringRuleOccurrenceCalculator.AddDays(historyEnd, window.Clear),
                responseLocalizer
            )
            .Where(date => date != dueDate)
            .ToHashSet();
        unexplainedDueDates.ExceptWith(
            PairAssignedTransactions(rule, rule.Transactions, historyStart, historyEnd).Keys
        );

        return accountTransactions
            .Where(other =>
                other != transaction
                && other.ID != transaction.ID
                && other.Deleted is null
                && other.RecurringRuleID is null
                && other.Date >= historyStart
                && other.Date <= historyEnd
                && Math.Sign(other.Amount) == Math.Sign(transaction.Amount)
                && GetMerchantMatch(rule, other, out _) == RecurringMerchantMatch.Same
            )
            .OrderBy(other => other.Date)
            .Any(other =>
            {
                var explainedBy = unexplainedDueDates
                    .Where(date => window.IsClear(date, other.Date))
                    .OrderBy(date => Math.Abs(date.DayNumber - other.Date.DayNumber))
                    .Select(date => (DateOnly?)date)
                    .FirstOrDefault();
                return explainedBy is null || !unexplainedDueDates.Remove(explainedBy.Value);
            });
    }

    private static RecurringMerchantMatch GetMerchantMatch(
        RecurringRule rule,
        Transaction transaction,
        out double specificity
    )
    {
        specificity = 0;
        if (!HasMerchant(rule))
        {
            return RecurringMerchantMatch.None;
        }

        // Names the user has confirmed also count, so one correction teaches the rule.
        var names = rule
            .Transactions.Where(assigned =>
                assigned != transaction
                && assigned.Deleted is null
                && assigned.RecurringLinkSource != RecurringLinkSource.Flexible
            )
            .Select(assigned => assigned.MerchantName)
            .Prepend(rule.MerchantName)
            .Distinct();
        var best = RecurringMerchantMatch.None;
        foreach (var name in names)
        {
            var match = RecurringMerchantMatcher.Compare(
                name,
                transaction.MerchantName,
                out var nameSpecificity
            );
            if (match > best || (match == best && nameSpecificity > specificity))
            {
                best = match;
                specificity = nameSpecificity;
            }
        }

        return best;
    }

    private static double GetScore(
        decimal expectedAmount,
        Transaction transaction,
        DateOnly dueDate,
        MatchWindow window,
        double specificity
    )
    {
        var dateScore =
            (double)Math.Abs(transaction.Date.DayNumber - dueDate.DayNumber)
            / Math.Max(1, window.Clear);
        var amountScore = Math.Min(
            1,
            GetAmountDifference(expectedAmount, transaction.Amount) / UsualAmountDifference
        );
        return dateScore + amountScore + (1 - specificity) / 4;
    }

    private static bool IsUsualAmount(RecurringRule rule, decimal expected, decimal actual)
    {
        if (GetAmountDifference(expected, actual) <= UsualAmountDifference)
        {
            return true;
        }
        if (rule.AmountMode == RecurringAmountMode.Fixed)
        {
            return false;
        }

        var recentAmounts = rule
            .Transactions.Where(transaction => transaction.Deleted is null)
            .OrderByDescending(transaction => transaction.Date)
            .Take(MaximumAmountHistory)
            .Select(transaction => Math.Abs((double)transaction.Amount))
            .ToList();
        var amount = Math.Abs((double)actual);
        return recentAmounts.Count >= MinimumAmountHistory
            && amount >= recentAmounts.Min() * (1 - UsualAmountDifference)
            && amount <= recentAmounts.Max() * (1 + UsualAmountDifference);
    }

    private static bool IsPlausibleAmount(RecurringRule rule, decimal expected, decimal actual)
    {
        if (rule.AmountMode == RecurringAmountMode.Fixed)
        {
            return GetAmountDifference(expected, actual) <= MaximumFixedAmountDifference;
        }

        var ratio = (double)actual / (double)expected;
        return ratio is <= MaximumAmountRatio and >= 1 / MaximumAmountRatio;
    }

    private static double GetAmountDifference(decimal expected, decimal actual) =>
        Math.Abs(((double)actual - (double)expected) / (double)expected);

    private static bool HasMerchant(RecurringRule rule) =>
        (rule.MerchantName ?? string.Empty).Any(char.IsLetterOrDigit);

    private static bool CategoryMatches(RecurringRule rule, Transaction transaction) =>
        !string.IsNullOrWhiteSpace(rule.Category)
        && AreEqual(rule.Category, transaction.Category)
        && (
            string.IsNullOrWhiteSpace(rule.Subcategory)
            || AreEqual(rule.Subcategory, transaction.Subcategory)
        );

    private static bool AreEqual(string? first, string? second) =>
        string.Equals(first?.Trim(), second?.Trim(), StringComparison.OrdinalIgnoreCase);

    private MatchWindow GetWindow(RecurringRule rule)
    {
        var gapDays = RecurringRuleOccurrenceCalculator.GetGapDays(
            RecurringCadenceSerializer.Deserialize(rule.Cadence, responseLocalizer)
        );
        var (clear, review) = gapDays switch
        {
            <= 3 => (1, 1),
            <= 8 => (3, 3),
            <= 16 => (5, 6),
            <= 45 => (7, 10),
            <= 200 => (10, 21),
            _ => (21, MaximumWindowDays),
        };

        // Never reach as far as the midpoint between two due dates.
        var limit = (int)Math.Min(MaximumWindowDays, Math.Max(0, (gapDays - 1) / 2));
        clear = Math.Min(clear, limit);
        return new MatchWindow(
            gapDays,
            clear,
            Math.Max(clear, Math.Min(rule.GracePeriodDays ?? 0, limit)),
            Math.Min(review, limit)
        );
    }
}
