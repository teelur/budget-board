using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.Service;

public partial class RecurringRuleService
{
    public async Task<IReadOnlyList<RecurringForecastOccurrenceResponse>> ReadForecastAsync(
        Guid userGuid,
        DateOnly month
    )
    {
        var monthStart = new DateOnly(month.Year, month.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var today = nowProvider.Today;
        if (monthEnd < today)
        {
            return [];
        }

        var userData = await GetCurrentUserAsync(userGuid);
        return ReadExpectedPayments(
            userData,
            userData.RecurringRules.Where(rule =>
                !RecurringTransactionMatcher.IsOutsideBudgets(rule.Category)
            ),
            // Unpaid payments count toward the current month, however long ago they were due.
            rule =>
                monthStart > today
                    ? monthStart
                    : RecurringRuleOccurrenceCalculator.GetLatestOccurrence(
                        rule,
                        today,
                        responseLocalizer
                    ) ?? today,
            monthEnd
        );
    }

    public async Task<IReadOnlyList<RecurringForecastOccurrenceResponse>> ReadExpectedPaymentsAsync(
        Guid userGuid,
        DateOnly start,
        DateOnly end
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        return ReadExpectedPayments(userData, userData.RecurringRules, _ => start, end);
    }

    public async Task<IReadOnlyList<RecurringMonthPaymentResponse>> ReadMonthPaymentsAsync(
        Guid userGuid,
        DateOnly? month = null
    )
    {
        var date = month ?? nowProvider.Today;
        var monthStart = new DateOnly(date.Year, date.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var userData = await GetCurrentUserAsync(userGuid);

        var responses = new List<RecurringMonthPaymentResponse>();
        foreach (
            var rule in userData.RecurringRules.Where(rule =>
                rule.IsActive && !rule.Account!.HideTransactions
            )
        )
        {
            var previousDate = month is null
                ? RecurringRuleOccurrenceCalculator.GetLatestOccurrence(
                    rule,
                    monthStart.AddDays(-1),
                    responseLocalizer
                )
                : null;
            var gapDays = RecurringRuleOccurrenceCalculator.GetGapDays(
                RecurringCadenceSerializer.Deserialize(rule.Cadence, responseLocalizer)
            );
            responses.AddRange(
                GetPayments(userData, rule, previousDate ?? monthStart, monthEnd)
                    .Where(payment => payment.DueDate >= monthStart || IsCarriedOver(payment))
                    .Select(payment => CreateMonthPaymentResponse(rule, payment, gapDays))
            );
        }

        return
        [
            .. responses
                .OrderBy(payment => payment.DueDate)
                .ThenBy(payment => payment.MerchantName),
        ];

        // A payment from last month that is still unpaid, or was only paid this month.
        // A match that is not linked yet counts as paying it.
        bool IsCarriedOver(Payment payment) =>
            (payment.PaidBy ?? payment.UnlinkedMatch) is Transaction transaction
                ? transaction.Date >= monthStart
                : payment.Status
                    is RecurringPaymentStatus.Due
                        or RecurringPaymentStatus.Late
                        or RecurringPaymentStatus.Missed;
    }

    private static RecurringMonthPaymentResponse CreateMonthPaymentResponse(
        RecurringRule rule,
        Payment payment,
        double gapDays
    )
    {
        var response = new RecurringMonthPaymentResponse
        {
            RuleID = rule.ID,
            DueDate = payment.DueDate,
            Status = payment.Status.ToString(),
            HasUnlinkedMatch = payment.HasUnlinkedMatch,
            GracePeriodEndDate =
                payment.Status == RecurringPaymentStatus.Due && rule.GracePeriodDays > 0
                    ? payment.DueDate.AddDays(rule.GracePeriodDays.Value)
                    : null,
            PaidDate = payment.PaidBy?.Date,
            MerchantName = rule.MerchantName,
            AccountName = rule.Account!.Name ?? string.Empty,
            IsOutsideBudgets = RecurringTransactionMatcher.IsOutsideBudgets(rule.Category),
        };
        if (payment.PaidBy is not null)
        {
            response.Amount = payment.PaidBy.Amount;
            response.SmallestAmount = payment.PaidBy.Amount;
            response.LargestAmount = payment.PaidBy.Amount;
            return response;
        }

        var estimate = RecurringAmountEstimator.Estimate(rule, payment.DueDate, gapDays);
        response.Amount = estimate.Amount;
        response.SmallestAmount = estimate.Smallest;
        response.LargestAmount = estimate.Largest;
        response.IsRangeFromHistory = estimate.IsRangeFromHistory;
        return response;
    }

    public async Task<IReadOnlyList<RecurringRuleTransactionResponse>> ReadPaymentCandidatesAsync(
        Guid userGuid,
        Guid recurringRuleID,
        DateOnly dueDate
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var rule = GetRecurringRuleById(userData, recurringRuleID);
        if (GetPayments(userData, rule, dueDate, dueDate).Count == 0)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["RecurringPaymentNotScheduledError"]
            );
        }

        // Linking a transaction pays the nearest open due date, so only offer those that would pay
        // this one.
        var paidDates = GetPaidTransactions(
            rule,
            RecurringRuleOccurrenceCalculator.AddDays(
                dueDate,
                -RecurringTransactionMatcher.MaximumWindowDays
            ),
            RecurringRuleOccurrenceCalculator.AddDays(
                dueDate,
                RecurringTransactionMatcher.MaximumWindowDays
            )
        )
            .Keys.ToList();
        return
        [
            .. userData
                .Accounts.First(account => account.ID == rule.AccountID)
                .Transactions.Where(transaction =>
                    transaction.Deleted is null
                    && transaction.RecurringRuleID is null
                    && Math.Sign(transaction.Amount) == Math.Sign(rule.Amount)
                    && matcher
                        .PairAssignedTransactions(rule, [transaction], dueDate, dueDate, paidDates)
                        .ContainsKey(dueDate)
                )
                .OrderByDescending(transaction =>
                    RecurringTransactionMatcher.CouldMatchMerchant(rule, transaction)
                )
                .ThenBy(transaction => Math.Abs(transaction.Date.DayNumber - dueDate.DayNumber))
                .Select(transaction => new RecurringRuleTransactionResponse(transaction)),
        ];
    }

    public async Task<IReadOnlyList<RecurringRuleTransactionResponse>> ReadTransactionsAsync(
        Guid userGuid,
        Guid recurringRuleID
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        return
        [
            .. GetRecurringRuleById(userData, recurringRuleID)
                .Transactions.Where(transaction => transaction.Deleted is null)
                .OrderByDescending(transaction => transaction.Date)
                .Select(transaction => new RecurringRuleTransactionResponse(transaction)),
        ];
    }

    public async Task SkipPaymentAsync(Guid userGuid, Guid recurringRuleID, DateOnly dueDate)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var rule = GetRecurringRuleById(userData, recurringRuleID);
        var payment =
            GetPayments(userData, rule, dueDate, dueDate).SingleOrDefault()
            ?? throw new BudgetBoardServiceException(
                responseLocalizer["RecurringPaymentNotScheduledError"]
            );
        if (payment.Status == RecurringPaymentStatus.Paid)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["RecurringPaymentAlreadyPaidError"]
            );
        }

        if (rule.Skips.All(skip => skip.DueDate != dueDate))
        {
            rule.Skips.Add(new RecurringRuleSkip { RecurringRuleID = rule.ID, DueDate = dueDate });
            await userDataContext.SaveChangesAsync();
        }
    }

    public async Task UndoSkipPaymentAsync(Guid userGuid, Guid recurringRuleID, DateOnly dueDate)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var rule = GetRecurringRuleById(userData, recurringRuleID);
        userDataContext.RecurringRuleSkips.RemoveRange(
            rule.Skips.Where(skip => skip.DueDate == dueDate)
        );

        await userDataContext.SaveChangesAsync();
    }

    /// <param name="UnlinkedMatch">The clear match of an unpaid payment that is not linked yet, if any.</param>
    /// <param name="PaidBy">The transaction that paid it, if any.</param>
    private sealed record Payment(
        DateOnly DueDate,
        RecurringPaymentStatus Status,
        Transaction? UnlinkedMatch,
        Transaction? PaidBy
    )
    {
        public bool HasUnlinkedMatch => UnlinkedMatch is not null;
    }

    /// <summary>
    /// Gets the payments of a rule that are due between two dates.
    /// </summary>
    private IReadOnlyList<Payment> GetPayments(
        ApplicationUser userData,
        RecurringRule rule,
        DateOnly start,
        DateOnly end
    )
    {
        var dueDates = RecurringRuleOccurrenceCalculator.GetOccurrences(
            rule,
            start,
            end,
            responseLocalizer
        );
        if (dueDates.Count == 0)
        {
            return [];
        }

        var today = nowProvider.Today;
        var latestDueDate = RecurringRuleOccurrenceCalculator.GetLatestOccurrence(
            rule,
            today,
            responseLocalizer
        );
        var onTimeDays = matcher.GetOnTimeDays(rule);
        var paidTransactions = GetPaidTransactions(rule, start, end);
        var skippedDates = rule.Skips.Select(skip => skip.DueDate).ToHashSet();
        var payments = dueDates.Select(dueDate => (DueDate: dueDate, Status: GetStatus(dueDate)));

        var unpaidDates = payments
            .Where(payment =>
                payment.Status
                    is RecurringPaymentStatus.Due
                        or RecurringPaymentStatus.Late
                        or RecurringPaymentStatus.Missed
            )
            .Select(payment => payment.DueDate)
            .ToList();
        var unlinkedMatches =
            unpaidDates.Count == 0
                ? []
                : FindMatches(userData, rule, unpaidDates)
                    .Where(match => match.IsClear && unpaidDates.Contains(match.DueDate))
                    .DistinctBy(match => match.DueDate)
                    .ToDictionary(match => match.DueDate, match => match.Transaction);
        return
        [
            .. payments.Select(payment => new Payment(
                payment.DueDate,
                payment.Status,
                unlinkedMatches.GetValueOrDefault(payment.DueDate),
                paidTransactions.GetValueOrDefault(payment.DueDate)
            )),
        ];

        RecurringPaymentStatus GetStatus(DateOnly dueDate)
        {
            if (paidTransactions.ContainsKey(dueDate))
            {
                return RecurringPaymentStatus.Paid;
            }
            if (skippedDates.Contains(dueDate))
            {
                return RecurringPaymentStatus.Skipped;
            }
            if (dueDate > today)
            {
                return RecurringPaymentStatus.Upcoming;
            }
            if (dueDate < latestDueDate)
            {
                return RecurringPaymentStatus.Missed;
            }
            return today.DayNumber - dueDate.DayNumber <= onTimeDays
                ? RecurringPaymentStatus.Due
                : RecurringPaymentStatus.Late;
        }
    }

    private IReadOnlyList<RecurringForecastOccurrenceResponse> ReadExpectedPayments(
        ApplicationUser userData,
        IEnumerable<RecurringRule> rules,
        Func<RecurringRule, DateOnly> getStart,
        DateOnly end
    )
    {
        var today = nowProvider.Today;
        var expected = new List<RecurringForecastOccurrenceResponse>();
        foreach (var rule in rules.Where(rule => rule.IsActive && !rule.Account!.HideTransactions))
        {
            // A clear match that is not linked yet already counts as a transaction.
            var payments = GetPayments(userData, rule, getStart(rule), end)
                .Where(payment =>
                    payment.Status
                        is RecurringPaymentStatus.Upcoming
                            or RecurringPaymentStatus.Due
                            or RecurringPaymentStatus.Late
                    && !payment.HasUnlinkedMatch
                )
                .ToList();
            if (payments.Count == 0)
            {
                continue;
            }

            var gapDays = RecurringRuleOccurrenceCalculator.GetGapDays(
                RecurringCadenceSerializer.Deserialize(rule.Cadence, responseLocalizer)
            );
            foreach (var payment in payments)
            {
                var estimate = RecurringAmountEstimator.Estimate(rule, payment.DueDate, gapDays);
                expected.Add(
                    new RecurringForecastOccurrenceResponse
                    {
                        RuleID = rule.ID,
                        Date = payment.DueDate,
                        ExpectedDate = payment.DueDate < today ? today : payment.DueDate,
                        Status = payment.Status.ToString(),
                        Amount = estimate.Amount,
                        SmallestAmount = estimate.Smallest,
                        LargestAmount = estimate.Largest,
                        IsRangeFromHistory = estimate.IsRangeFromHistory,
                        MerchantName = rule.MerchantName,
                        AccountID = rule.AccountID,
                        AccountName = rule.Account!.Name ?? string.Empty,
                        Category = rule.Category,
                        Subcategory = rule.Subcategory,
                    }
                );
            }
        }

        return
        [
            .. expected
                .OrderBy(occurrence => occurrence.Date)
                .ThenBy(occurrence => occurrence.MerchantName),
        ];
    }

    /// <summary>
    /// Gets the first due date from today that is neither paid nor skipped.
    /// </summary>
    private DateOnly? GetNextOpenDate(RecurringRule rule)
    {
        var searchDays = RecurringRuleOccurrenceCalculator.GetSearchDays(
            RecurringCadenceSerializer.Deserialize(rule.Cadence, responseLocalizer)
        );
        var lastDate = rule.EndDate ?? DateOnly.MaxValue;
        var start = nowProvider.Today > rule.StartDate ? nowProvider.Today : rule.StartDate;
        while (start <= lastDate)
        {
            var end = RecurringRuleOccurrenceCalculator.AddDays(start, searchDays);
            var paidTransactions = GetPaidTransactions(rule, start, end);
            foreach (
                var dueDate in RecurringRuleOccurrenceCalculator.GetOccurrences(
                    rule,
                    start,
                    end,
                    responseLocalizer
                )
            )
            {
                if (
                    !paidTransactions.ContainsKey(dueDate)
                    && rule.Skips.All(skip => skip.DueDate != dueDate)
                )
                {
                    return dueDate;
                }
            }

            if (end == DateOnly.MaxValue)
            {
                break;
            }
            start = end.AddDays(1);
        }

        return null;
    }

    /// <summary>
    /// Gets the due dates that already have a transaction, with that transaction.
    /// </summary>
    private Dictionary<DateOnly, Transaction> GetPaidTransactions(
        RecurringRule rule,
        DateOnly start,
        DateOnly end
    )
    {
        var paidTransactions = GetPairedOccurrences(rule, responseLocalizer, start, end)
            .ToDictionary(pair => pair.Value, pair => pair.Key);
        var nearbyPairs = GetPairedOccurrences(
            rule,
            responseLocalizer,
            RecurringRuleOccurrenceCalculator.AddDays(
                start,
                -RecurringTransactionMatcher.MaximumWindowDays
            ),
            RecurringRuleOccurrenceCalculator.AddDays(
                end,
                RecurringTransactionMatcher.MaximumWindowDays
            )
        );

        // Transactions can now be linked further from their due date. Links that predate this keep
        // their original pairing for upcoming payments, so existing forecasts do not change. They
        // still count for past payments, which would otherwise look late.
        var today = nowProvider.Today;
        var distantTransactions = new Dictionary<DateOnly, Transaction>();
        foreach (var hasLinkSource in new[] { true, false })
        {
            var pairs = matcher.PairAssignedTransactions(
                rule,
                rule.Transactions.Where(transaction =>
                    transaction.RecurringLinkSource is not null == hasLinkSource
                    && !nearbyPairs.ContainsKey(transaction)
                ),
                start,
                end,
                nearbyPairs.Values.Concat(distantTransactions.Keys)
            );
            foreach (
                var (dueDate, transaction) in pairs.Where(pair =>
                    (hasLinkSource || pair.Key <= today)
                    && Math.Abs(pair.Key.DayNumber - pair.Value.Date.DayNumber)
                        > MatchDateWindowDays
                )
            )
            {
                distantTransactions.TryAdd(dueDate, transaction);
            }
        }

        foreach (var (dueDate, transaction) in distantTransactions)
        {
            paidTransactions.TryAdd(dueDate, transaction);
        }
        return paidTransactions;
    }

    private static bool IsTransactionMatch(
        RecurringRule rule,
        Transaction transaction,
        IStringLocalizer<ResponseStrings> responseLocalizer
    )
    {
        if (
            !AreEqual(rule.MerchantName, transaction.MerchantName)
            || !AreEqual(rule.Category, transaction.Category)
            || !AreEqual(rule.Subcategory, transaction.Subcategory)
            || !IsAmountWithinTolerance(GetMatchingAmount(rule), transaction.Amount)
        )
        {
            return false;
        }

        return GetPairedOccurrences(
                rule,
                responseLocalizer,
                transaction.Date.AddDays(-MatchDateWindowDays),
                transaction.Date.AddDays(MatchDateWindowDays),
                transaction
            )
            .ContainsKey(transaction);
    }

    private static IReadOnlyDictionary<Transaction, DateOnly> GetPairedOccurrences(
        RecurringRule rule,
        IStringLocalizer<ResponseStrings> responseLocalizer,
        DateOnly? requestedRangeStart = null,
        DateOnly? requestedRangeEnd = null,
        Transaction? additionalTransaction = null
    )
    {
        var transactions = rule
            .Transactions.Where(transaction =>
                transaction.Deleted is null
                && transaction != additionalTransaction
                && IsWithinExpandedRange(transaction.Date, requestedRangeStart, requestedRangeEnd)
            )
            .ToList();
        if (additionalTransaction is not null)
        {
            transactions.Add(additionalTransaction);
        }

        if (transactions.Count == 0)
        {
            return new Dictionary<Transaction, DateOnly>();
        }

        var earliestDate = requestedRangeStart ?? transactions.Min(transaction => transaction.Date);
        var latestDate = requestedRangeEnd ?? transactions.Max(transaction => transaction.Date);
        var occurrenceRangeStart = DateOnly.FromDayNumber(
            Math.Max(DateOnly.MinValue.DayNumber, earliestDate.DayNumber - MatchDateWindowDays)
        );
        var occurrenceRangeEnd = DateOnly.FromDayNumber(
            Math.Min(DateOnly.MaxValue.DayNumber, latestDate.DayNumber + MatchDateWindowDays)
        );
        var occurrences = RecurringRuleOccurrenceCalculator
            .GetOccurrences(rule, occurrenceRangeStart, occurrenceRangeEnd, responseLocalizer)
            .ToHashSet();
        var remainingTransactions = transactions.ToHashSet();
        var remainingOccurrences = occurrences.ToHashSet();
        var pairs = new List<(Transaction Transaction, DateOnly Occurrence)>();

        while (remainingTransactions.Count > 0 && remainingOccurrences.Count > 0)
        {
            var edges = remainingTransactions
                .SelectMany(transaction =>
                    remainingOccurrences
                        .Where(occurrence =>
                            Math.Abs(transaction.Date.DayNumber - occurrence.DayNumber)
                            <= MatchDateWindowDays
                        )
                        .Select(occurrence =>
                            (
                                Transaction: transaction,
                                Occurrence: occurrence,
                                Distance: Math.Abs(
                                    transaction.Date.DayNumber - occurrence.DayNumber
                                )
                            )
                        )
                )
                .ToList();
            if (edges.Count == 0)
            {
                break;
            }

            var nearestDistance = edges.Min(edge => edge.Distance);
            var nearestEdges = edges.Where(edge => edge.Distance == nearestDistance).ToList();
            var transactionCounts = nearestEdges
                .GroupBy(edge => edge.Transaction)
                .ToDictionary(group => group.Key, group => group.Count());
            var occurrenceCounts = nearestEdges
                .GroupBy(edge => edge.Occurrence)
                .ToDictionary(group => group.Key, group => group.Count());
            var unambiguousPairs = nearestEdges.Where(edge =>
                transactionCounts[edge.Transaction] == 1 && occurrenceCounts[edge.Occurrence] == 1
            );
            var pairCount = 0;
            foreach (var edge in unambiguousPairs)
            {
                pairs.Add((edge.Transaction, edge.Occurrence));
                remainingTransactions.Remove(edge.Transaction);
                remainingOccurrences.Remove(edge.Occurrence);
                pairCount++;
            }

            if (pairCount == 0)
            {
                break;
            }
        }

        return pairs.ToDictionary(pair => pair.Transaction, pair => pair.Occurrence);
    }

    private static bool IsWithinExpandedRange(
        DateOnly date,
        DateOnly? rangeStart,
        DateOnly? rangeEnd
    )
    {
        if (rangeStart is null || rangeEnd is null)
        {
            return true;
        }

        return date.DayNumber >= rangeStart.Value.DayNumber - MatchDateWindowDays
            && date.DayNumber <= rangeEnd.Value.DayNumber + MatchDateWindowDays;
    }

    /// <summary>
    /// Gets the amount used to match transactions. This stays separate from the estimates shown to
    /// the user so that better estimates never change which transactions match.
    /// </summary>
    private static decimal GetMatchingAmount(RecurringRule rule)
    {
        if (rule.AmountMode == RecurringAmountMode.Fixed || rule.Transactions.Count < 2)
        {
            return rule.Amount;
        }

        var amounts = rule
            .Transactions.Where(transaction => transaction.Deleted is null)
            .Select(transaction => transaction.Amount)
            .OrderBy(amount => amount)
            .ToList();
        if (amounts.Count < 2)
        {
            return rule.Amount;
        }

        var middle = amounts.Count / 2;
        return amounts.Count % 2 == 0
            ? (amounts[middle - 1] + amounts[middle]) / 2
            : amounts[middle];
    }

    private static bool IsAmountWithinTolerance(decimal expected, decimal actual)
    {
        if (expected == 0)
        {
            return actual == 0;
        }

        return Math.Abs(actual - expected) <= Math.Abs(expected) * MatchAmountTolerance;
    }

    private static bool AreEqual(string? first, string? second) =>
        string.Equals(Normalize(first), Normalize(second), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string? value) =>
        new([.. (value ?? string.Empty).Where(char.IsLetterOrDigit)]);
}
