using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public class RecurringRuleService(
    ILogger<IRecurringRuleService> logger,
    UserDataContext userDataContext,
    INowProvider nowProvider,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : IRecurringRuleService
{
    private const int MatchDateWindowDays = 5;
    private static readonly decimal MatchAmountTolerance = 0.2M;

    // Edited transactions older than this only match when every field agrees, so changing past
    // transactions does not rewrite a rule's history.
    private const int EditedTransactionMatchDays = 45;

    private readonly RecurringTransactionMatcher matcher = new(
        GetMatchingAmount,
        responseLocalizer
    );

    public async Task CreateRecurringRuleAsync(
        Guid userGuid,
        IRecurringRuleRequest request,
        IEnumerable<Guid>? transactionIDs = null
    )
    {
        ValidateRequest(request);
        var userData = await GetCurrentUserAsync(userGuid);
        var foundAccount =
            userData.Accounts.FirstOrDefault(a => a.ID == request.AccountID)
            ?? throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleAccountNotFoundError"]
            );

        var transactions = (transactionIDs ?? Enumerable.Empty<Guid>())
            .Distinct()
            .Select(transactionID => GetTransactionById(userData, transactionID))
            .ToList();
        foreach (var transaction in transactions)
        {
            if (transaction.AccountID != request.AccountID)
            {
                throw new BudgetBoardServiceException(
                    responseLocalizer["RecurringRuleAccountMismatchError"]
                );
            }
            if (transaction.RecurringRuleID.HasValue)
            {
                throw new BudgetBoardServiceException(
                    responseLocalizer["TransactionAlreadyRecurringError"]
                );
            }
        }

        var rule = new RecurringRule
        {
            UserID = userGuid,
            AccountID = request.AccountID,
            Account = foundAccount,
            MerchantName = request.MerchantName,
            Category = request.Category,
            Subcategory = request.Subcategory,
            Cadence = RecurringCadenceSerializer.Serialize(request.Cadence, responseLocalizer),
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            IsActive = request.IsActive,
            AmountMode = ParseAmountMode(request.AmountMode),
            Amount = request.Amount,
        };

        foreach (var transaction in transactions)
        {
            rule.Transactions.Add(transaction);
            transaction.RecurringRule = rule;
            transaction.RecurringLinkSource = RecurringLinkSource.Manual;
        }

        userDataContext.RecurringRules.Add(rule);
        foreach (var match in await FindMatchesAsync(userData, rule))
        {
            if (match.IsClear)
            {
                ApplyMatch(match);
            }
        }

        await userDataContext.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<IRecurringRuleResponse>> ReadRecurringRulesAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        return
        [
            .. userData
                .RecurringRules.OrderBy(rule => rule.StartDate)
                .ThenBy(rule => rule.MerchantName)
                .Select(rule =>
                    (IRecurringRuleResponse)
                        new RecurringRuleResponse(rule, nowProvider.Today, responseLocalizer)
                ),
        ];
    }

    public async Task UpdateRecurringRuleAsync(Guid userGuid, IRecurringRuleUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var rule = GetRecurringRuleById(userData, request.ID);
        var account = GetAccountById(userData, request.AccountID);

        ValidateRequest(request);

        rule.AccountID = request.AccountID;
        rule.Account = account;
        rule.MerchantName = request.MerchantName;
        rule.Category = request.Category;
        rule.Subcategory = request.Subcategory;
        rule.Cadence = RecurringCadenceSerializer.Serialize(request.Cadence, responseLocalizer);
        rule.StartDate = request.StartDate;
        rule.EndDate = request.EndDate;
        rule.IsActive = request.IsActive;
        rule.AmountMode = ParseAmountMode(request.AmountMode);
        rule.Amount = request.Amount;

        await userDataContext.SaveChangesAsync();
    }

    public async Task DeleteRecurringRuleAsync(Guid userGuid, Guid recurringRuleID)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var rule = GetRecurringRuleById(userData, recurringRuleID);

        // The database only clears the rule itself, which would leave the link source behind.
        foreach (var transaction in rule.Transactions.ToList())
        {
            ClearRule(transaction);
        }

        userDataContext.RecurringRules.Remove(rule);
        await userDataContext.SaveChangesAsync();
    }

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

        var rangeStart =
            monthStart > today || monthStart.Month != today.Month || monthStart.Year != today.Year
                ? monthStart
                : today;

        var userData = await GetCurrentUserAsync(userGuid);
        var rules = userData
            .RecurringRules.Where(rule =>
                rule.IsActive
                && rule.StartDate <= monthEnd
                && (rule.EndDate is null || rule.EndDate.Value >= rangeStart)
                && rule.Account!.HideTransactions == false
            )
            .ToList();
        var filteredRules = rules.Where(rule => !IsExcludedBudgetCategory(rule.Category)).ToList();

        var forecast = new List<RecurringForecastOccurrenceResponse>();
        foreach (var rule in filteredRules)
        {
            var dates = RecurringRuleOccurrenceCalculator.GetOccurrences(
                rule,
                rangeStart,
                monthEnd,
                responseLocalizer
            );
            var gapDays = RecurringRuleOccurrenceCalculator.GetGapDays(
                RecurringCadenceSerializer.Deserialize(rule.Cadence, responseLocalizer)
            );

            var paidDates = GetPaidDates(rule, rangeStart, monthEnd);
            foreach (var date in dates)
            {
                if (paidDates.Contains(date))
                {
                    continue;
                }

                var estimate = RecurringAmountEstimator.Estimate(rule, date, gapDays);
                forecast.Add(
                    new RecurringForecastOccurrenceResponse
                    {
                        RuleID = rule.ID,
                        Date = date,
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
            .. forecast
                .OrderBy(occurrence => occurrence.Date)
                .ThenBy(occurrence => occurrence.MerchantName),
        ];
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
            ) || !CanMatch(transaction)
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
                !IsExcludedBudgetCategory(rule.Category)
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

        return
        [
            .. (await FindMatchesAsync(userData, rule)).Select(
                match => new RecurringRuleMatchResponse
                {
                    TransactionID = match.Transaction.ID,
                    Date = match.Transaction.Date,
                    DueDate = match.DueDate,
                    Amount = match.Transaction.Amount,
                    MerchantName = match.Transaction.MerchantName,
                    IsClearMatch = match.IsClear,
                    Reason = match.Reason.ToString(),
                }
            ),
        ];
    }

    public async Task ExcludeTransactionsAsync(
        Guid userGuid,
        Guid recurringRuleID,
        IEnumerable<Guid> transactionIDs
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var rule = GetRecurringRuleById(userData, recurringRuleID);
        var transactions = transactionIDs
            .Distinct()
            .Select(transactionID => GetTransactionById(userData, transactionID))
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
        var userData = await GetCurrentUserAsync(userGuid);
        var rule =
            userData.RecurringRules.FirstOrDefault(r => r.ID == recurringRuleID)
            ?? throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleNotFoundError"]
            );

        var transactions = transactionIDs
            .Distinct()
            .Select(transactionID => GetTransactionById(userData, transactionID))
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
        var userData = await GetCurrentUserAsync(userGuid);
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

    private async Task<ApplicationUser> GetCurrentUserAsync(Guid id)
    {
        return await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            id,
            users =>
                users
                    .Include(u => u.RecurringRules)
                    .ThenInclude(r => r.Account)
                    .Include(u => u.RecurringRules)
                    .ThenInclude(r => r.Transactions)
                    .Include(u => u.RecurringRules)
                    .ThenInclude(r => r.Exclusions)
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Transactions)
        );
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
            .Transactions.Where(other =>
                other.AccountID == transaction.AccountID
                && other.Deleted == null
                && other.Date >= start
                && other.Date <= end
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

    private async Task<IReadOnlyList<RecurringMatch>> FindMatchesAsync(
        ApplicationUser userData,
        RecurringRule rule
    )
    {
        if (!rule.IsActive || IsExcludedBudgetCategory(rule.Category))
        {
            return [];
        }

        var accountTransactions = userData
            .Accounts.First(account => account.ID == rule.AccountID)
            .Transactions.ToList();
        var transferLinks = await userDataContext
            .TransactionLinks.Where(link =>
                link.SourceTransaction!.AccountID == rule.AccountID
                || link.TargetTransaction!.AccountID == rule.AccountID
            )
            .Select(link => new { link.SourceTransactionID, link.TargetTransactionID })
            .ToListAsync();
        var transferIDs = transferLinks
            .SelectMany(link => new[] { link.SourceTransactionID, link.TargetTransactionID })
            .ToHashSet();

        return matcher.FindTransactions(
            rule,
            [
                .. userData.RecurringRules.Where(other =>
                    other.AccountID == rule.AccountID && !IsExcludedBudgetCategory(other.Category)
                ),
            ],
            [
                .. accountTransactions.Where(transaction =>
                    transaction.RecurringRule is null
                    && transaction.RecurringRuleID is null
                    && CanMatch(transaction)
                    && !transferIDs.Contains(transaction.ID)
                ),
            ],
            accountTransactions
        );
    }

    private static bool CanMatch(Transaction transaction) =>
        transaction.Deleted is null
        && !IsExcludedBudgetCategory(transaction.Category)
        && transaction.SourceTransactionLink is null
        && transaction.TargetTransactionLink is null;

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
                Transactions =
                [
                    .. rule.Transactions.Where(transaction =>
                        transaction.RecurringLinkSource != RecurringLinkSource.Flexible
                    ),
                ],
            };

    /// <summary>
    /// Gets the due dates that already have a transaction.
    /// </summary>
    private HashSet<DateOnly> GetPaidDates(RecurringRule rule, DateOnly start, DateOnly end)
    {
        var paidDates = GetPairedOccurrences(rule, responseLocalizer, start, end)
            .Values.ToHashSet();

        // Transactions can now be linked further from their due date. Links that predate this
        // keep their original pairing, so existing forecasts do not change.
        if (rule.Transactions.All(transaction => transaction.RecurringLinkSource is null))
        {
            return paidDates;
        }

        var nearbyPairs = GetPairedOccurrences(
            rule,
            responseLocalizer,
            start.AddDays(-RecurringTransactionMatcher.MaximumWindowDays),
            end.AddDays(RecurringTransactionMatcher.MaximumWindowDays)
        );
        var distantPairs = matcher.PairAssignedTransactions(
            rule,
            rule.Transactions.Where(transaction =>
                transaction.RecurringLinkSource is not null && !nearbyPairs.ContainsKey(transaction)
            ),
            start,
            end,
            nearbyPairs.Values
        );
        paidDates.UnionWith(
            distantPairs
                .Where(pair =>
                    Math.Abs(pair.Key.DayNumber - pair.Value.Date.DayNumber) > MatchDateWindowDays
                )
                .Select(pair => pair.Key)
        );
        return paidDates;
    }

    private RecurringRule GetRecurringRuleById(ApplicationUser user, Guid recurringRuleID)
    {
        return user.RecurringRules.FirstOrDefault(r => r.ID == recurringRuleID)
            ?? throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleNotFoundError"]
            );
    }

    private Account GetAccountById(ApplicationUser user, Guid accountID)
    {
        return user.Accounts.FirstOrDefault(a => a.ID == accountID)
            ?? throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleAccountNotFoundError"]
            );
    }

    private Transaction GetTransactionById(ApplicationUser user, Guid transactionID)
    {
        return user.Accounts.SelectMany(a => a.Transactions)
                .FirstOrDefault(t => t.ID == transactionID)
            ?? throw new BudgetBoardServiceException(responseLocalizer["TransactionNotFoundError"]);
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

    private static bool IsExcludedBudgetCategory(string? category) =>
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

    private void ValidateCadence(RecurringCadence cadence)
    {
        try
        {
            RecurringCadenceSerializer.Validate(cadence, responseLocalizer);
        }
        catch (RecurringCadenceValidationException)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleInvalidCadenceError"]
            );
        }
    }

    private RecurringAmountMode ParseAmountMode(string amountMode)
    {
        if (Enum.TryParse<RecurringAmountMode>(amountMode, true, out var parsed))
        {
            return parsed;
        }

        throw new BudgetBoardServiceException(
            responseLocalizer["RecurringRuleInvalidAmountModeError"]
        );
    }

    private void ValidateRequest(IRecurringRuleRequest request)
    {
        ValidateCadence(request.Cadence);
        ParseAmountMode(request.AmountMode);
        if (request.AccountID == Guid.Empty || request.StartDate == DateOnly.MinValue)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleAccountAndStartDateRequiredError"]
            );
        }
        if (request.EndDate.HasValue && request.EndDate.Value < request.StartDate)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleEndDateBeforeStartDateError"]
            );
        }
        if (request.Amount == 0)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleZeroAmountError"]
            );
        }
    }
}
