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

public partial class RecurringRuleService(
    ILogger<IRecurringRuleService> logger,
    UserDataContext userDataContext,
    INowProvider nowProvider,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : IRecurringRuleService
{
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
        var userData = await GetCurrentUserAsync(userGuid, withHistory: false, transactionIds: []);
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
        var userData = await GetCurrentUserAsync(userGuid, withHistory: false);
        var rule = GetRecurringRuleById(userData, recurringRuleID);

        // The database only clears the rule itself, which would leave the link source behind.
        foreach (var transaction in rule.Transactions.ToList())
        {
            ClearRule(transaction);
        }

        userDataContext.RecurringRules.Remove(rule);
        await userDataContext.SaveChangesAsync();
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

    /// <param name="id">The user to load.</param>
    /// <param name="withHistory">
    /// Whether to load the accounts' transactions, which matching payments needs.
    /// </param>
    /// <param name="transactionIds">
    /// Limits those transactions, and the rules' linked ones, to these. Empty loads none.
    /// </param>
    private async Task<ApplicationUser> GetCurrentUserAsync(
        Guid id,
        bool withHistory = true,
        IReadOnlyCollection<Guid>? transactionIds = null
    )
    {
        var loadAll = transactionIds is null;
        var ids = transactionIds ?? [];

        return await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            id,
            users =>
            {
                var query = users
                    .Include(u => u.RecurringRules)
                    .ThenInclude(r => r.Account)
                    .Include(u => u.RecurringRules)
                    .ThenInclude(r => r.Transactions.Where(t => loadAll || ids.Contains(t.ID)))
                    .Include(u => u.RecurringRules)
                    .ThenInclude(r => r.Exclusions)
                    .Include(u => u.RecurringRules)
                    .ThenInclude(r => r.Skips);

                return withHistory
                    ? query
                        .Include(u => u.Accounts)
                        .ThenInclude(a => a.Transactions.Where(t => loadAll || ids.Contains(t.ID)))
                    : query.Include(u => u.Accounts);
            }
        );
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
