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
    private const int MaximumGracePeriodDays = 60;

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
        var rule = AddRule(userData, request, transactionIDs);
        LinkClearMatches(FindMatches(userData, rule));

        await userDataContext.SaveChangesAsync();
    }

    public async Task<RecurringRulePreviewResponse> PreviewRecurringRuleAsync(
        Guid userGuid,
        RecurringRulePreviewRequest request
    )
    {
        ValidateRequest(request);
        var userData = await GetCurrentUserAsync(userGuid);

        // This makes the same changes as saving would, so the preview cannot disagree with the
        // result, and then forgets them.
        try
        {
            RecurringRule rule;
            if (request.ID is Guid ruleID)
            {
                rule = GetRecurringRuleById(userData, ruleID);
                ApplyRequest(userData, rule, request);
            }
            else
            {
                rule = AddRule(userData, request, request.TransactionIDs);
            }

            var matches = FindMatches(userData, rule);
            var response = new RecurringRulePreviewResponse
            {
                Matches = [.. matches.Select(CreateMatchResponse)],
            };
            if (request.ID is null)
            {
                LinkClearMatches(matches);
                // Adds the matches to the rule's transactions, which saving would otherwise do.
                userDataContext.ChangeTracker.DetectChanges();
            }

            var estimate = RecurringAmountEstimator.Estimate(
                rule,
                GetNextOpenDate(rule) ?? nowProvider.Today,
                RecurringRuleOccurrenceCalculator.GetGapDays(request.Cadence)
            );
            response.EstimatedAmount = estimate.Amount;
            response.SmallestAmount = estimate.Smallest;
            response.LargestAmount = estimate.Largest;
            response.IsRangeFromHistory = estimate.IsRangeFromHistory;
            return response;
        }
        finally
        {
            userDataContext.ChangeTracker.Clear();
        }
    }

    private RecurringRule AddRule(
        ApplicationUser userData,
        IRecurringRuleRequest request,
        IEnumerable<Guid>? transactionIDs
    )
    {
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
            UserID = userData.Id,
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
            GracePeriodDays = request.GracePeriodDays,
        };

        foreach (var transaction in transactions)
        {
            rule.Transactions.Add(transaction);
            transaction.RecurringRule = rule;
            transaction.RecurringLinkSource = RecurringLinkSource.Manual;
        }

        userDataContext.RecurringRules.Add(rule);
        return rule;
    }

    private static void LinkClearMatches(IEnumerable<RecurringMatch> matches)
    {
        foreach (var match in matches.Where(match => match.IsClear))
        {
            ApplyMatch(match);
        }
    }

    public async Task<IReadOnlyList<IRecurringRuleResponse>> ReadRecurringRulesAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        return
        [
            .. userData
                .RecurringRules.OrderBy(rule => rule.StartDate)
                .ThenBy(rule => rule.MerchantName)
                .Select(rule => (IRecurringRuleResponse)CreateRuleResponse(userData, rule)),
        ];
    }

    public async Task UpdateRecurringRuleAsync(Guid userGuid, IRecurringRuleUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var rule = GetRecurringRuleById(userData, request.ID);

        ValidateRequest(request);
        ApplyRequest(userData, rule, request);

        await userDataContext.SaveChangesAsync();
    }

    private void ApplyRequest(
        ApplicationUser userData,
        RecurringRule rule,
        IRecurringRuleRequest request
    )
    {
        var account = GetAccountById(userData, request.AccountID);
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
        rule.GracePeriodDays = request.GracePeriodDays;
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

    public async Task<
        IReadOnlyList<RecurringRuleTransactionResponse>
    > ReadPaymentCandidatesAsync(Guid userGuid, Guid recurringRuleID, DateOnly dueDate)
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
            ) || transaction.Deleted is not null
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

    private RecurringRuleResponse CreateRuleResponse(ApplicationUser userData, RecurringRule rule)
    {
        var today = nowProvider.Today;
        if (!rule.IsActive)
        {
            return new RecurringRuleResponse(rule, today, null, [], responseLocalizer);
        }

        var nextDate = GetNextOpenDate(rule);
        var latestDate = GetLatestDueDate(today);
        var previousDate = latestDate is null
            ? null
            : GetLatestDueDate(latestDate.Value.AddDays(-1));
        var payments = GetPayments(
                userData,
                rule,
                previousDate ?? latestDate ?? today,
                nextDate ?? latestDate ?? today
            )
            // Before the latest payment, only show what the user may still want to deal with.
            .Where(payment =>
                payment.DueDate != previousDate
                || payment.Status is RecurringPaymentStatus.Missed or RecurringPaymentStatus.Skipped
            );

        return new RecurringRuleResponse(
            rule,
            today,
            nextDate,
            [
                .. payments.Select(payment => new RecurringPaymentResponse
                {
                    DueDate = payment.DueDate,
                    Status = payment.Status.ToString(),
                    HasUnlinkedMatch = payment.HasUnlinkedMatch,
                }),
            ],
            responseLocalizer
        );

        DateOnly? GetLatestDueDate(DateOnly date) =>
            RecurringRuleOccurrenceCalculator.GetLatestOccurrence(rule, date, responseLocalizer);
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
                    .Include(u => u.RecurringRules)
                    .ThenInclude(r => r.Skips)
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
        if (request.GracePeriodDays is < 0 or > MaximumGracePeriodDays)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["RecurringRuleInvalidGracePeriodError", MaximumGracePeriodDays]
            );
        }
    }
}
