using System.Data;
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

public partial class TransactionService(
    ILogger<ITransactionService> logger,
    UserDataContext userDataContext,
    INowProvider nowProvider,
    IAutomaticTransactionCategorizerService automaticTransactionCategorizerService,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer,
    ITagService tagService,
    IRecurringRuleService recurringRuleService,
    INotificationActivityService notificationActivityService
) : ITransactionService
{
    /// <inheritdoc />
    public async Task CreateTransactionAsync(
        Guid userGuid,
        ITransactionCreateRequest request,
        bool deferSave = false
    )
    {
        await RunBalanceChangeAsync(
            userGuid,
            !deferSave,
            () => CreateForUserAsync(userGuid, request, deferSave)
        );
    }

    private async Task CreateForUserAsync(
        Guid userGuid,
        ITransactionCreateRequest request,
        bool deferSave
    )
    {
        var userData = await GetCurrentUserAsync(userGuid, []);
        await CreateTransactionAsync(userData, request, deferSave, null);
    }

    /// <inheritdoc />
    public async Task CreateTransactionAsync(
        ApplicationUser userData,
        ITransactionCreateRequest request,
        bool deferSave = false
    )
    {
        await RunBalanceChangeAsync(
            userData.Id,
            !deferSave,
            async () =>
            {
                await RefreshManualBalancesAsync(userData, request.AccountID);
                return await CreateTransactionAsync(userData, request, deferSave, null);
            }
        );
    }

    private async Task<Transaction> CreateTransactionAsync(
        ApplicationUser userData,
        ITransactionCreateRequest request,
        bool deferSave,
        Guid? transactionId,
        bool applyAutomaticAssociations = true
    )
    {
        var source = TransactionSource.Manual;
        if (
            request.Source is not null
            && !EnumText<TransactionSource>.TryParse(request.Source, out source)
        )
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["InvalidTransactionSourceError"]
            );
        }

        var account = GetAccountByID(userData, request.AccountID);

        var newTransaction = new Transaction
        {
            ID = transactionId ?? Guid.NewGuid(),
            SyncID = request.SyncID,
            Amount = request.Amount,
            Date = request.Date,
            Category = request.Category,
            Subcategory = request.Subcategory,
            MerchantName = request.MerchantName,
            Notes = request.Notes,
            Source = source,
            AccountID = request.AccountID,
            Account = account,
        };
        await notificationActivityService.TrackBudgetMonthAsync(userData.Id, newTransaction.Date);
        if (applyAutomaticAssociations)
        {
            await automaticTransactionCategorizerService.AutoCategorizeTransactionAsync(
                userData.Id,
                newTransaction
            );
        }

        userDataContext.Transactions.Add(newTransaction);
        var tags = request.Tags?.ToArray();
        if (tags != null && tags.Length > 0)
        {
            await tagService.ApplyTagChangesAsync(userData.Id, newTransaction, tags, null);
        }
        if (applyAutomaticAssociations)
        {
            await recurringRuleService.MatchTransactionAsync(userData.Id, newTransaction);
        }

        // Manual accounts need to manually update the balance
        if (account.Source == AccountSource.Manual)
        {
            UpdateBalancesForNewTransaction(account, request);
        }

        if (!deferSave)
        {
            await userDataContext.SaveChangesAsync();
            await notificationActivityService.TrackTransactionCreatedAsync(
                userData.Id,
                newTransaction
            );
        }

        return newTransaction;

        void UpdateBalancesForNewTransaction(Account account, ITransactionCreateRequest transaction)
        {
            CreateBalanceForDateIfNotExists(account, transaction.Date);

            var affectedBalances = account.Balances.Where(b => b.Date >= transaction.Date).ToList();
            foreach (var balance in affectedBalances)
            {
                balance.Amount += transaction.Amount;
            }
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ITransactionResponse>> CreateTransferAsync(
        Guid userGuid,
        ITransactionTransferCreateRequest request
    )
    {
        if (request.Amount <= 0)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionTransferAmountError"]
            );
        }
        if (request.SourceAccountID == request.DestinationAccountID)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionLinkSameAccountError"]
            );
        }

        return await RunBalanceChangeAsync(
            userGuid,
            true,
            () => CreateTransferSidesAsync(userGuid, request)
        );
    }

    private async Task<IReadOnlyList<ITransactionResponse>> CreateTransferSidesAsync(
        Guid userGuid,
        ITransactionTransferCreateRequest request
    )
    {
        var userData = await GetCurrentUserAsync(userGuid, []);
        var sourceAccount = GetAccountByID(userData, request.SourceAccountID);
        var destinationAccount = GetAccountByID(userData, request.DestinationAccountID);
        if (sourceAccount.Deleted != null || destinationAccount.Deleted != null)
        {
            throw new BudgetBoardServiceException(responseLocalizer["TransactionLinkDeletedError"]);
        }

        var merchantName = string.IsNullOrWhiteSpace(request.MerchantName)
            ? null
            : request.MerchantName;
        var sourceMerchantName =
            merchantName
            ?? responseLocalizer["TransactionTransferToMerchantName", destinationAccount.Name];
        var destinationMerchantName =
            merchantName
            ?? responseLocalizer["TransactionTransferFromMerchantName", sourceAccount.Name];

        var sourceTransaction = await CreateTransactionAsync(
            userData,
            new TransactionCreateRequest
            {
                Amount = -request.Amount,
                Date = request.Date,
                Category = TransferCategory,
                MerchantName = sourceMerchantName,
                Notes = request.Notes,
                Tags = request.Tags,
                Source = EnumText<TransactionSource>.From(TransactionSource.Manual),
                AccountID = sourceAccount.ID,
            },
            true,
            Guid.NewGuid(),
            false
        );
        var destinationTransaction = await CreateTransactionAsync(
            userData,
            new TransactionCreateRequest
            {
                Amount = request.Amount,
                Date = request.Date,
                Category = TransferCategory,
                MerchantName = destinationMerchantName,
                Notes = request.Notes,
                Tags = request.Tags,
                Source = EnumText<TransactionSource>.From(TransactionSource.Manual),
                AccountID = destinationAccount.ID,
            },
            true,
            Guid.NewGuid(),
            false
        );

        var result = await LinkTransactionsAsync(
            userData,
            sourceTransaction,
            destinationTransaction,
            true
        );
        await userDataContext.SaveChangesAsync();

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ITransactionResponse>> ReadTransactionsAsync(
        Guid userGuid,
        int? year,
        int? month,
        bool includeHiddenAccounts,
        bool includeHiddenCategory,
        bool includeDeleted
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);

        var transactions = userData.Accounts.SelectMany(t => t.Transactions);

        if (!includeDeleted)
        {
            transactions = transactions.Where(t => t.Deleted == null);
        }

        if (!includeHiddenAccounts)
        {
            transactions = transactions.Where(t => t.Account!.HideTransactions is false);
        }

        if (!includeHiddenCategory)
        {
            transactions = transactions.Where(t =>
                t.Category != TransactionCategoriesConstants.HideFromBudgetsCategory
            );
        }

        if (year != null)
        {
            transactions = transactions.Where(t => t.Date.Year == year);
        }
        if (month != null)
        {
            transactions = transactions.Where(t => t.Date.Month == month);
        }

        var excludedIds = await GoalTransferHelpers.GetExcludedTransactionIdsAsync(
            userDataContext,
            userData.Id
        );

        return transactions
            .OrderByDescending(t => t.Date)
            .Select(t => new TransactionResponse(t)
            {
                ExcludedFromTotals = excludedIds.Contains(t.ID),
            })
            .ToList();
    }

    /// <inheritdoc />
    public async Task UpdateTransactionsAsync(
        Guid userGuid,
        IEnumerable<ITransactionUpdateRequest> requests,
        bool deferSave = false
    )
    {
        await RunBalanceChangeAsync(
            userGuid,
            !deferSave,
            () => ApplyTransactionUpdatesAsync(userGuid, requests, deferSave)
        );
    }

    private async Task ApplyTransactionUpdatesAsync(
        Guid userGuid,
        IEnumerable<ITransactionUpdateRequest> requests,
        bool deferSave
    )
    {
        var updates = requests.ToList();
        var userData = await GetCurrentUserAsync(userGuid, updates.Select(r => r.ID).ToList());
        var removedTagIds = new HashSet<Guid>();
        foreach (var request in updates)
        {
            removedTagIds.UnionWith(await ApplyTransactionUpdateAsync(userData, request));
        }

        await tagService.DeleteOrphanedTagsAsync(userData.Id, removedTagIds);

        if (!deferSave)
        {
            await userDataContext.SaveChangesAsync();
        }
    }

    /// <returns>The tags removed from the transaction, which may no longer be in use.</returns>
    private async Task<IEnumerable<Guid>> ApplyTransactionUpdateAsync(
        ApplicationUser userData,
        ITransactionUpdateRequest request
    )
    {
        var transaction = GetTransactionByID(userData, request.ID);
        var originalAmount = transaction.Amount;
        var originalDate = transaction.Date;
        var originalDetails = GetRecurringMatchDetails(transaction);
        var finalAmount = request.Amount ?? originalAmount;
        var finalDate = request.Date ?? originalDate;
        await notificationActivityService.TrackBudgetMonthAsync(userData.Id, originalDate);
        await notificationActivityService.TrackBudgetMonthAsync(userData.Id, finalDate);

        var linkedTransaction = GetLinkedTransaction(transaction);
        if (
            linkedTransaction != null
            && request.Amount.HasValue
            && !AreOppositeAmounts(finalAmount, linkedTransaction.Amount)
        )
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionLinkedAmountUpdateError"]
            );
        }

        ApplyRequestedValues(transaction, request);

        IEnumerable<Guid> removedTagIds = [];
        if (request.AddTags is not null || request.RemoveTags is not null)
        {
            removedTagIds = await tagService.ApplyTagChangesAsync(
                userData.Id,
                transaction,
                request.AddTags,
                request.RemoveTags
            );
        }

        await recurringRuleService.MatchUpdatedTransactionAsync(
            userData.Id,
            transaction,
            GetRecurringMatchDetails(transaction) != originalDetails
        );

        if (transaction.Account!.Source == AccountSource.Manual)
        {
            SubtractAmountFromBalances(transaction, originalAmount, originalDate);
            CreateBalanceForDateIfNotExists(transaction.Account, finalDate);
            AddAmountToBalances(transaction, finalAmount, finalDate);
        }

        return removedTagIds;
    }

    private static void ApplyRequestedValues(
        Transaction transaction,
        ITransactionUpdateRequest request
    )
    {
        if (request.Amount.HasValue)
        {
            transaction.Amount = request.Amount.Value;
        }
        if (request.Date.HasValue)
        {
            transaction.Date = request.Date.Value;
        }
        if (request.Category.IsSpecified)
        {
            transaction.Category = request.Category.Value;
        }
        if (request.Subcategory.IsSpecified)
        {
            transaction.Subcategory = request.Subcategory.Value;
        }
        if (request.MerchantName.IsSpecified)
        {
            transaction.MerchantName = request.MerchantName.Value;
        }
        if (request.Notes is not null)
        {
            transaction.Notes = request.Notes;
        }
    }

    /// <summary>
    /// The values recurring rules match on.
    /// </summary>
    private static (string?, string?, string?, decimal, DateOnly) GetRecurringMatchDetails(
        Transaction transaction
    ) =>
        (
            transaction.MerchantName,
            transaction.Category,
            transaction.Subcategory,
            transaction.Amount,
            transaction.Date
        );

    /// <inheritdoc />
    public async Task DeleteTransactionsAsync(
        Guid userGuid,
        IEnumerable<Guid> transactionIds,
        bool deferSave = false
    )
    {
        await RunBalanceChangeAsync(
            userGuid,
            !deferSave,
            () => SoftDeleteAsync(userGuid, transactionIds, deferSave)
        );
    }

    private async Task SoftDeleteAsync(
        Guid userGuid,
        IEnumerable<Guid> transactionIds,
        bool deferSave
    )
    {
        var uniqueTransactionIds = transactionIds.Distinct().ToList();
        var userData = await GetCurrentUserAsync(userGuid, uniqueTransactionIds);
        var removedTagIds = new HashSet<Guid>();
        var linksToRemove = new HashSet<TransactionLink>();
        foreach (var transactionId in uniqueTransactionIds)
        {
            var transaction = GetTransactionByID(userData, transactionId);
            // Deleting twice would take the amount out of the balances twice.
            if (transaction.Deleted != null)
            {
                continue;
            }

            await notificationActivityService.TrackBudgetMonthAsync(userGuid, transaction.Date);

            var linkedTransactionLink = GetTransactionLink(transaction);
            if (linkedTransactionLink != null)
            {
                linksToRemove.Add(linkedTransactionLink);
            }

            transaction.Deleted = nowProvider.UtcNow;
            transaction.Category = null;
            transaction.Subcategory = null;
            removedTagIds.UnionWith(await tagService.RemoveAllTagsAsync(transaction));

            if (transaction.Account!.Source == AccountSource.Manual)
            {
                SubtractAmountFromBalances(transaction, transaction.Amount, transaction.Date);
            }
        }

        userDataContext.TransactionLinks.RemoveRange(linksToRemove);

        await tagService.DeleteOrphanedTagsAsync(userData.Id, removedTagIds);

        if (!deferSave)
        {
            await SaveDeletedStateAsync();
        }
    }

    /// <inheritdoc />
    public async Task RestoreTransactionsAsync(
        Guid userGuid,
        IEnumerable<Guid> transactionIds,
        bool deferSave = false
    )
    {
        await RunBalanceChangeAsync(
            userGuid,
            !deferSave,
            () => UndoSoftDeleteAsync(userGuid, transactionIds, deferSave)
        );
    }

    private async Task UndoSoftDeleteAsync(
        Guid userGuid,
        IEnumerable<Guid> transactionIds,
        bool deferSave
    )
    {
        var uniqueTransactionIds = transactionIds.Distinct().ToList();
        var userData = await GetCurrentUserAsync(userGuid, uniqueTransactionIds);
        foreach (var transactionId in uniqueTransactionIds)
        {
            var transaction = GetTransactionByID(userData, transactionId);
            if (transaction.Deleted == null)
            {
                continue;
            }

            await notificationActivityService.TrackBudgetMonthAsync(userGuid, transaction.Date);

            transaction.Deleted = null;

            if (transaction.Account!.Source == AccountSource.Manual)
            {
                CreateBalanceForDateIfNotExists(transaction.Account, transaction.Date);
                AddAmountToBalances(transaction, transaction.Amount, transaction.Date);
            }
        }

        if (!deferSave)
        {
            await SaveDeletedStateAsync();
        }
    }

    /// <inheritdoc />
    public async Task SplitTransactionAsync(
        Guid userGuid,
        ITransactionSplitRequest transactionSplitRequest
    )
    {
        await RunBalanceChangeAsync(
            userGuid,
            true,
            () => SplitAsync(userGuid, transactionSplitRequest)
        );
    }

    private async Task SplitAsync(Guid userGuid, ITransactionSplitRequest transactionSplitRequest)
    {
        var userData = await GetCurrentUserAsync(userGuid, [transactionSplitRequest.ID]);
        var transaction = GetTransactionByID(userData, transactionSplitRequest.ID);

        if (GetTransactionLink(transaction) != null)
        {
            throw new BudgetBoardServiceException(responseLocalizer["TransactionLinkedSplitError"]);
        }

        if (Math.Abs(transaction.Amount) <= Math.Abs(transactionSplitRequest.Amount))
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionSplitInvalidAmountLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionSplitInvalidAmountError"]
            );
        }

        await UpdateTransactionsAsync(
            userGuid,
            new TransactionUpdateRequest[]
            {
                new()
                {
                    ID = transaction.ID,
                    Amount = transaction.Amount - transactionSplitRequest.Amount,
                },
            },
            true
        );

        var splitTransaction = await CreateTransactionAsync(
            userData,
            new TransactionCreateRequest
            {
                SyncID = transaction.SyncID,
                Amount = transactionSplitRequest.Amount,
                Date = transaction.Date,
                Category = transactionSplitRequest.Category,
                Subcategory = transactionSplitRequest.Subcategory,
                MerchantName = transaction.MerchantName,
                Source = EnumText<TransactionSource>.From(transaction.Source),
                AccountID = transaction.AccountID,
            },
            true,
            null
        );

        await userDataContext.SaveChangesAsync();
        await notificationActivityService.TrackTransactionCreatedAsync(userGuid, splitTransaction);
    }

    /// <summary>
    /// Runs a change under the user's balance lock. Budgets are compared from just before the
    /// change to just after it, both while holding the lock, and notifications are sent once the
    /// change is committed.
    /// </summary>
    private async Task<T> RunBalanceChangeAsync<T>(Guid userId, bool notify, Func<Task<T>> change)
    {
        INotificationActivityScope? notificationScope = null;
        try
        {
            return await BalanceLock.RunAsync(
                userDataContext,
                userId,
                async () =>
                {
                    notificationScope = notify
                        ? await notificationActivityService.BeginAsync(userId)
                        : null;
                    var result = await change();
                    if (notificationScope is not null)
                    {
                        await notificationScope.CaptureOutcomeAsync();
                    }
                    return result;
                }
            );
        }
        finally
        {
            if (notificationScope is not null)
            {
                await notificationScope.DisposeAsync();
            }
        }
    }

    private Task RunBalanceChangeAsync(Guid userId, bool notify, Func<Task> change) =>
        RunBalanceChangeAsync(
            userId,
            notify,
            async () =>
            {
                await change();
                return true;
            }
        );

    /// <summary>
    /// A caller's data may have been loaded long before the lock was taken, for example at the
    /// start of a sync, so reload the balances that are about to be added to.
    /// </summary>
    private async Task RefreshManualBalancesAsync(ApplicationUser userData, Guid accountId)
    {
        var account = userData.Accounts.FirstOrDefault(a => a.ID == accountId);
        if (account?.Source != AccountSource.Manual)
        {
            return;
        }

        var loadedBalances = account
            .Balances.Where(b => userDataContext.Entry(b).State == EntityState.Unchanged)
            .ToList();
        foreach (var balance in loadedBalances)
        {
            var entry = userDataContext.Entry(balance);
            await entry.ReloadAsync();
            if (entry.State == EntityState.Detached)
            {
                account.Balances.Remove(balance);
            }
        }

        // Adds any balances created since the caller loaded the account.
        await userDataContext.Balances.Where(b => b.AccountID == accountId).LoadAsync();
    }

    private async Task SaveDeletedStateAsync()
    {
        try
        {
            await userDataContext.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionChangedError"],
                exception
            );
        }
    }

    /// <summary>
    /// Loads the user with their accounts, balances, settings and categories, plus transactions.
    /// </summary>
    /// <param name="id">The user to load.</param>
    /// <param name="transactionIds">
    /// The transactions the operation works on, which are loaded along with any transaction linked
    /// to them. When null, every transaction is loaded.
    /// </param>
    private async Task<ApplicationUser> GetCurrentUserAsync(
        Guid id,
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
                users
                    .Include(u => u.Accounts)
                    .ThenInclude(a =>
                        a.Transactions.Where(t =>
                            loadAll
                            || ids.Contains(t.ID)
                            || (
                                t.SourceTransactionLink != null
                                && ids.Contains(t.SourceTransactionLink.TargetTransactionID)
                            )
                            || (
                                t.TargetTransactionLink != null
                                && ids.Contains(t.TargetTransactionLink.SourceTransactionID)
                            )
                        )
                    )
                    .ThenInclude(t => t.TransactionTags)
                    .ThenInclude(transactionTag => transactionTag.Tag)
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Transactions)
                    .ThenInclude(t => t.SourceTransactionLink)
                    .ThenInclude(link => link!.TargetTransaction)
                    .ThenInclude(transaction => transaction!.Account)
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Transactions)
                    .ThenInclude(t => t.TargetTransactionLink)
                    .ThenInclude(link => link!.SourceTransaction)
                    .ThenInclude(transaction => transaction!.Account)
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Balances)
                    .Include(u => u.UserSettings)
                    .Include(u => u.TransactionCategories)
        );
    }

    private Transaction GetTransactionByID(ApplicationUser userData, Guid transactionID)
    {
        var transaction = userData
            .Accounts.SelectMany(a => a.Transactions)
            .FirstOrDefault(t => t.ID == transactionID);
        if (transaction == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionNotFoundLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["TransactionNotFoundError"]);
        }
        return transaction;
    }

    private Account GetAccountByID(ApplicationUser userData, Guid accountID)
    {
        var account = userData.Accounts.FirstOrDefault(a => a.ID == accountID);
        if (account == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionAccountNotFoundLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionAccountNotFoundError"]
            );
        }

        return account;
    }
}
