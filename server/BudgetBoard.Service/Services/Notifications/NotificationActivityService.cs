using System.Globalization;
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

public sealed class NotificationActivityService(
    UserDataContext userDataContext,
    IBudgetService budgetService,
    ITransactionCategoryService transactionCategoryService,
    INotificationDispatcher notificationDispatcher,
    INowProvider nowProvider,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer,
    ILogger<NotificationActivityService> logger
) : INotificationActivityService
{
    private const int MaxTransactionDetails = 10;
    private static readonly string[] TransactionActivityEventTypes =
    [
        NotificationEventTypes.TransactionsAdded,
        NotificationEventTypes.TransactionsNeedCategorization,
        NotificationEventTypes.LargeTransactionsAdded,
    ];
    private static readonly string[] ActivityEventTypes =
    [
        NotificationEventTypes.BudgetWarning,
        .. TransactionActivityEventTypes,
    ];
    private ActivityBatch? currentBatch;

    public async Task<INotificationActivityScope> BeginAsync(Guid userId)
    {
        if (currentBatch?.UserId == userId)
        {
            return new ActivityScope(this, currentBatch, isOwner: false);
        }

        var enabledEventTypes = await GetEnabledEventTypesSafelyAsync(userId, ActivityEventTypes);
        var hasBudgetWarningDestination = enabledEventTypes.Contains(
            NotificationEventTypes.BudgetWarning
        );
        var hasTransactionActivityDelivery = TransactionActivityEventTypes.Any(
            enabledEventTypes.Contains
        );
        var budgetSnapshots = new Dictionary<DateOnly, BudgetSnapshot>();
        if (hasBudgetWarningDestination)
        {
            var currentMonth = GetMonthStart(nowProvider.Today);
            try
            {
                budgetSnapshots[currentMonth] = await CaptureBudgetSnapshotAsync(
                    userId,
                    currentMonth
                );
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "{LogMessage}",
                    logLocalizer["NotificationActivityCaptureFailedLog", exception.GetType().Name]
                );
            }
        }

        var batch = new ActivityBatch(
            userId,
            budgetSnapshots,
            currentBatch,
            hasBudgetWarningDestination,
            hasTransactionActivityDelivery
        );
        currentBatch = batch;
        return new ActivityScope(this, batch, isOwner: true);
    }

    public async Task TrackBudgetMonthAsync(Guid userId, DateOnly transactionDate)
    {
        var batch = currentBatch;
        if (batch?.UserId != userId || !batch.HasBudgetWarningDestination)
        {
            return;
        }

        var month = GetMonthStart(transactionDate);
        if (batch.BudgetSnapshots.ContainsKey(month))
        {
            return;
        }

        try
        {
            batch.BudgetSnapshots[month] = await CaptureBudgetSnapshotAsync(userId, month);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["NotificationActivityCaptureFailedLog", exception.GetType().Name]
            );
        }
    }

    public async Task TrackTransactionCreatedAsync(Guid userId, Transaction transaction)
    {
        if (currentBatch?.UserId == userId)
        {
            if (currentBatch.HasTransactionActivityDelivery)
            {
                currentBatch.Transactions.TryAdd(transaction.ID, transaction);
            }
            return;
        }

        var enabledEventTypes = await GetEnabledEventTypesSafelyAsync(
            userId,
            TransactionActivityEventTypes
        );
        if (enabledEventTypes.Count > 0)
        {
            await DispatchTransactionEventsAsync(userId, [transaction]);
        }
    }

    private async Task CaptureOutcomeAsync(ActivityBatch batch)
    {
        foreach (var month in batch.BudgetSnapshots.Keys)
        {
            try
            {
                batch.Outcomes[month] = await CaptureBudgetSnapshotAsync(batch.UserId, month);
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "{LogMessage}",
                    logLocalizer["NotificationActivityCaptureFailedLog", exception.GetType().Name]
                );
            }
        }
    }

    private async Task CompleteAsync(ActivityBatch batch)
    {
        if (batch.IsCompleted)
        {
            return;
        }

        batch.IsCompleted = true;
        try
        {
            foreach (
                var (month, previousSnapshot) in batch.BudgetSnapshots.OrderBy(entry => entry.Key)
            )
            {
                try
                {
                    var currentSnapshot =
                        batch.Outcomes.GetValueOrDefault(month)
                        ?? await CaptureBudgetSnapshotAsync(batch.UserId, month);
                    await DispatchBudgetWarningsAsync(
                        batch.UserId,
                        previousSnapshot,
                        currentSnapshot
                    );
                }
                catch (Exception exception)
                {
                    logger.LogWarning(
                        "{LogMessage}",
                        logLocalizer[
                            "NotificationActivityCaptureFailedLog",
                            exception.GetType().Name
                        ]
                    );
                }
            }

            if (batch.HasTransactionActivityDelivery)
            {
                try
                {
                    await DispatchTransactionEventsAsync(
                        batch.UserId,
                        batch.Transactions.Values.ToList()
                    );
                }
                catch (Exception exception)
                {
                    logger.LogWarning(
                        "{LogMessage}",
                        logLocalizer[
                            "NotificationActivityDispatchFailedLog",
                            exception.GetType().Name
                        ]
                    );
                }
            }
        }
        finally
        {
            if (ReferenceEquals(currentBatch, batch))
            {
                currentBatch = batch.Previous;
            }
        }
    }

    private async Task<IReadOnlySet<string>> GetEnabledEventTypesSafelyAsync(
        Guid userId,
        IReadOnlyCollection<string> eventTypes
    )
    {
        try
        {
            return await notificationDispatcher.GetEnabledEventTypesAsync(userId, eventTypes);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["NotificationActivityDispatchFailedLog", exception.GetType().Name]
            );
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    private async Task<BudgetSnapshot> CaptureBudgetSnapshotAsync(Guid userId, DateOnly month)
    {
        var monthEnd = month.AddMonths(1).AddDays(-1);
        var settings = await userDataContext.UserSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(userSettings => userSettings.UserID == userId);
        var budgets = await budgetService.ReadBudgetsAsync(userId, month);
        var categories = await transactionCategoryService.ReadTransactionCategoriesAsync(userId);
        var categoryTypes = categories
            .GroupBy(category => category.Value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First().CategoryType,
                StringComparer.OrdinalIgnoreCase
            );
        var transactions = await userDataContext.Transactions
            .AsNoTracking()
            .Where(transaction =>
                transaction.Account!.UserID == userId
                && transaction.Account.HideTransactions == false
                && transaction.Deleted == null
                && transaction.Category != TransactionCategoriesConstants.HideFromBudgetsCategory
                && transaction.Date >= month
                && transaction.Date <= monthEnd
            )
            .Select(transaction => new
            {
                transaction.ID,
                transaction.Category,
                transaction.Subcategory,
                transaction.Amount,
            })
            .ToListAsync();

        var excludedIds = await GoalTransferHelpers.GetExcludedTransactionIdsAsync(
            userDataContext,
            userId
        );
        var amountsByCategory = new Dictionary<string, decimal>(
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var transaction in transactions.Where(t => !excludedIds.Contains(t.ID)))
        {
            var category = transaction.Category ?? string.Empty;
            AddAmount(category, transaction.Amount);
            if (
                !string.IsNullOrEmpty(transaction.Subcategory)
                && !transaction.Subcategory.Equals(category, StringComparison.OrdinalIgnoreCase)
            )
            {
                AddAmount(transaction.Subcategory, transaction.Amount);
            }
        }

        var budgetStates = new Dictionary<Guid, BudgetState>();
        foreach (var budget in budgets)
        {
            var categoryType = categoryTypes.GetValueOrDefault(
                budget.Category,
                TransactionCategoryTypes.Expense
            );
            var signedAmount = amountsByCategory.GetValueOrDefault(budget.Category);
            var spent = categoryType == TransactionCategoryTypes.Income
                ? signedAmount
                : -signedAmount;
            var availableLimit = budget.Limit + budget.Rollover;
            var percentUsed = availableLimit > 0 ? spent / availableLimit * 100 : 0;

            budgetStates[budget.ID] = new BudgetState(
                budget.Category,
                budget.Limit,
                budget.Rollover,
                spent,
                percentUsed
            );
        }

        return new BudgetSnapshot(
            settings?.BudgetWarningThreshold ?? 80,
            budgetStates
        );

        void AddAmount(string category, decimal amount)
        {
            amountsByCategory[category] = amountsByCategory.GetValueOrDefault(category) + amount;
        }
    }

    private async Task DispatchBudgetWarningsAsync(
        Guid userId,
        BudgetSnapshot previous,
        BudgetSnapshot current
    )
    {
        if (
            previous.WarningThreshold <= 0
            || current.WarningThreshold != previous.WarningThreshold
        )
        {
            return;
        }

        foreach (var (budgetId, previousBudget) in previous.Budgets)
        {
            if (
                !current.Budgets.TryGetValue(budgetId, out var currentBudget)
                || previousBudget.Limit != currentBudget.Limit
                || previousBudget.Rollover != currentBudget.Rollover
                || previousBudget.PercentUsed >= previous.WarningThreshold
                || currentBudget.PercentUsed < previous.WarningThreshold
            )
            {
                continue;
            }

            await TryDispatchAsync(
                new NotificationEvent(
                    userId,
                    NotificationEventTypes.BudgetWarning,
                    responseLocalizer["NotificationBudgetWarning", currentBudget.Category],
                    responseLocalizer[
                        "NotificationBudgetWarningDetails",
                        previous.WarningThreshold,
                        FormatAmount(currentBudget.Spent),
                        FormatAmount(currentBudget.Limit + currentBudget.Rollover)
                    ]
                )
            );
        }
    }

    private async Task DispatchTransactionEventsAsync(
        Guid userId,
        IReadOnlyCollection<Transaction> transactions
    )
    {
        var eligibleTransactions = transactions
            .Where(transaction =>
                transaction.Deleted == null
                && transaction.Account?.HideTransactions == false
                && !string.Equals(
                    transaction.Category,
                    TransactionCategoriesConstants.TransferCategory,
                    StringComparison.OrdinalIgnoreCase
                )
                && transaction.SourceTransactionLink is null
                && transaction.TargetTransactionLink is null
            )
            .ToList();
        if (eligibleTransactions.Count == 0)
        {
            return;
        }

        var settings = await userDataContext.UserSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(userSettings => userSettings.UserID == userId);
        var transactionSummary = BuildTransactionSummary(eligibleTransactions, settings);
        await TryDispatchAsync(
            new NotificationEvent(
                userId,
                NotificationEventTypes.TransactionsAdded,
                responseLocalizer["NotificationTransactionsAdded", eligibleTransactions.Count],
                BuildTransactionDetails(transactionSummary),
                transactionSummary
            )
        );

        var uncategorizedTransactions = eligibleTransactions
            .Where(transaction => string.IsNullOrWhiteSpace(transaction.Category))
            .ToList();
        if (uncategorizedTransactions.Count > 0)
        {
            var uncategorizedSummary = BuildTransactionSummary(
                uncategorizedTransactions,
                settings
            );
            await TryDispatchAsync(
                new NotificationEvent(
                    userId,
                    NotificationEventTypes.TransactionsNeedCategorization,
                    responseLocalizer[
                        "NotificationTransactionsNeedCategorization",
                        uncategorizedTransactions.Count
                    ],
                    BuildTransactionDetails(uncategorizedSummary),
                    uncategorizedSummary
                )
            );
        }

        var threshold = settings?.LargeTransactionThreshold;
        if (threshold is not > 0)
        {
            return;
        }

        var largeTransactions = eligibleTransactions
            .Where(transaction =>
                transaction.Amount >= threshold.Value || transaction.Amount <= -threshold.Value
            )
            .ToList();
        if (largeTransactions.Count == 0)
        {
            return;
        }

        var largeTransactionSummary = BuildTransactionSummary(largeTransactions, settings);
        await TryDispatchAsync(
            new NotificationEvent(
                userId,
                NotificationEventTypes.LargeTransactionsAdded,
                responseLocalizer["NotificationLargeTransactionsAdded", largeTransactions.Count],
                BuildTransactionDetails(largeTransactionSummary),
                largeTransactionSummary
            )
        );
    }

    private NotificationTransactionSummary BuildTransactionSummary(
        IReadOnlyCollection<Transaction> transactions,
        UserSettings? settings
    )
    {
        var culture = string.IsNullOrWhiteSpace(settings?.Language)
            || settings.Language == SupportedLanguages.SystemDefault
            ? CultureInfo.CurrentCulture
            : CultureInfo.GetCultureInfo(settings.Language);
        var dateFormat = GetTransactionDateFormat(settings?.DateFormat, culture);
        var currencyCode = settings?.Currency ?? "USD";
        var decimalPlaces = settings?.DecimalPlaces ?? 2;
        var numberFormat = (NumberFormatInfo)culture.NumberFormat.Clone();
        numberFormat.CurrencySymbol = GetCurrencySymbol(currencyCode);
        numberFormat.CurrencyDecimalDigits = decimalPlaces;

        var items = transactions
            .Take(MaxTransactionDetails)
            .Select(transaction =>
            {
                var merchant = string.IsNullOrWhiteSpace(transaction.MerchantName)
                    ? responseLocalizer["NotificationUnknownMerchant"].Value
                    : transaction.MerchantName.Trim();
                var category = GetTransactionCategory(transaction);
                return new NotificationTransactionItem(
                    transaction.Date,
                    merchant,
                    category,
                    transaction.Amount,
                    transaction.Date.ToString(dateFormat, culture),
                    FormatAmount(transaction.Amount, numberFormat)
                );
            })
            .ToList();

        return new NotificationTransactionSummary(
            currencyCode,
            decimalPlaces,
            items,
            Math.Max(0, transactions.Count - items.Count)
        );
    }

    private string BuildTransactionDetails(NotificationTransactionSummary summary)
    {
        var details = summary
            .Items.Select(item =>
                responseLocalizer[
                    "NotificationTransactionDetail",
                    item.DisplayDate,
                    item.Merchant,
                    item.Category,
                    item.DisplayAmount
                ].Value
            )
            .ToList();
        if (summary.OmittedCount > 0)
        {
            details.Add(
                responseLocalizer[
                    "NotificationMoreTransactions",
                    summary.OmittedCount
                ].Value
            );
        }

        return string.Join(Environment.NewLine, details);
    }

    private string GetTransactionCategory(Transaction transaction)
    {
        var category = string.IsNullOrWhiteSpace(transaction.Category)
            ? null
            : transaction.Category.Trim();
        var subcategory = string.IsNullOrWhiteSpace(transaction.Subcategory)
            ? null
            : transaction.Subcategory.Trim();

        if (category is null && subcategory is null)
        {
            return responseLocalizer["NotificationUncategorized"].Value;
        }
        if (category is null || subcategory is null)
        {
            return category ?? subcategory!;
        }
        if (category.Equals(subcategory, StringComparison.OrdinalIgnoreCase))
        {
            return category;
        }

        return $"{category}: {subcategory}";
    }

    private static string GetTransactionDateFormat(string? dateFormat, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(dateFormat) || dateFormat == "default")
        {
            return culture.DateTimeFormat.ShortDatePattern;
        }

        return dateFormat
            .Replace("YYYY", "yyyy", StringComparison.Ordinal)
            .Replace("DD", "dd", StringComparison.Ordinal);
    }

    private static string GetCurrencySymbol(string currencyCode)
    {
        var region = CultureInfo
            .GetCultures(CultureTypes.SpecificCultures)
            .Select(culture => new RegionInfo(culture.Name))
            .FirstOrDefault(region =>
                region.ISOCurrencySymbol.Equals(currencyCode, StringComparison.OrdinalIgnoreCase)
            );
        return region?.CurrencySymbol ?? currencyCode;
    }

    private static string FormatAmount(decimal amount, NumberFormatInfo numberFormat)
    {
        var formattedAmount = amount.ToString("C", numberFormat);
        return amount > 0
            ? $"{numberFormat.PositiveSign}{formattedAmount}"
            : formattedAmount;
    }

    private async Task TryDispatchAsync(NotificationEvent notification)
    {
        try
        {
            await notificationDispatcher.DispatchAsync(notification);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["NotificationActivityDispatchFailedLog", exception.GetType().Name]
            );
        }
    }

    private static string FormatAmount(decimal amount) =>
        amount.ToString("0.##", CultureInfo.InvariantCulture);

    private static DateOnly GetMonthStart(DateOnly date) => new(date.Year, date.Month, 1);

    private sealed record BudgetSnapshot(
        int WarningThreshold,
        IReadOnlyDictionary<Guid, BudgetState> Budgets
    );

    private sealed record BudgetState(
        string Category,
        decimal Limit,
        decimal Rollover,
        decimal Spent,
        decimal PercentUsed
    );

    private sealed class ActivityBatch(
        Guid userId,
        Dictionary<DateOnly, BudgetSnapshot> budgetSnapshots,
        ActivityBatch? previous,
        bool hasBudgetWarningDestination,
        bool hasTransactionActivityDelivery
    )
    {
        public Guid UserId { get; } = userId;
        public Dictionary<DateOnly, BudgetSnapshot> BudgetSnapshots { get; } = budgetSnapshots;
        public ActivityBatch? Previous { get; } = previous;
        public bool HasBudgetWarningDestination { get; } = hasBudgetWarningDestination;
        public bool HasTransactionActivityDelivery { get; } = hasTransactionActivityDelivery;
        public Dictionary<DateOnly, BudgetSnapshot> Outcomes { get; } = [];
        public Dictionary<Guid, Transaction> Transactions { get; } = [];
        public bool IsCompleted { get; set; }
    }

    private sealed class ActivityScope(
        NotificationActivityService service,
        ActivityBatch batch,
        bool isOwner
    ) : INotificationActivityScope
    {
        public Task CaptureOutcomeAsync() =>
            isOwner ? service.CaptureOutcomeAsync(batch) : Task.CompletedTask;

        public Task CompleteAsync() => isOwner ? service.CompleteAsync(batch) : Task.CompletedTask;

        public async ValueTask DisposeAsync()
        {
            await CompleteAsync();
        }
    }
}
