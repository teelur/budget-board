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

public class TransactionService(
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
    private const int DefaultLinkCandidateDateWindowDays = 3;
    private const string TransferCategory = "Transfer";

    /// <inheritdoc />
    public async Task CreateTransactionAsync(
        Guid userGuid,
        ITransactionCreateRequest request,
        bool deferSave = false
    )
    {
        await using var notificationScope = deferSave
            ? null
            : await notificationActivityService.BeginAsync(userGuid);
        var userData = await GetCurrentUserAsync(userGuid);
        await CreateTransactionAsync(userData, request, deferSave);
    }

    /// <inheritdoc />
    public async Task CreateTransactionAsync(
        ApplicationUser userData,
        ITransactionCreateRequest request,
        bool deferSave = false
    )
    {
        await using var notificationScope = deferSave
            ? null
            : await notificationActivityService.BeginAsync(userData.Id);
        await CreateTransactionAsync(userData, request, deferSave, null);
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
        await using var notificationScope = await notificationActivityService.BeginAsync(userGuid);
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

        var userData = await GetCurrentUserAsync(userGuid);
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
    public async Task<string> AutoCategorizeTransactionsAsync(Guid userGuid)
    {
        var predictions =
            await automaticTransactionCategorizerService.PredictUncategorizedTransactionsAsync(
                userGuid
            );

        var categorizedCount =
            predictions.Updates.Count > 0
                ? await ApplyPredictionsAsync(userGuid, predictions.Updates)
                : 0;

        return responseLocalizer[
            "AutoCategorizerRunSummary",
            categorizedCount,
            predictions.UncategorizedCount
        ];
    }

    /// <summary>
    /// Saves predictions for the transactions that are still eligible, since they may have
    /// changed while the predictions were being made.
    /// </summary>
    /// <returns>The number of transactions categorized.</returns>
    private async Task<int> ApplyPredictionsAsync(
        Guid userGuid,
        IReadOnlyList<ITransactionUpdateRequest> predictions
    )
    {
        // Owned out here so that notifications are sent after the database transaction commits.
        await using var notificationScope = await notificationActivityService.BeginAsync(userGuid);

        if (!userDataContext.Database.IsNpgsql())
        {
            return await ApplyAsync();
        }

        var categorizedCount = 0;
        await new SingleAttemptExecutionStrategy(userDataContext).ExecuteAsync(async () =>
        {
            // A change committed by someone else after the eligibility check fails the save
            // instead of being overwritten.
            await using var databaseTransaction =
                await userDataContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
            categorizedCount = await ApplyAsync();
            await databaseTransaction.CommitAsync();
        });
        return categorizedCount;

        async Task<int> ApplyAsync()
        {
            // Reload rather than reuse the entities read before predicting.
            userDataContext.ChangeTracker.Clear();

            var predictedIds = predictions.Select(p => p.ID).ToList();
            var eligibleIds = (
                await userDataContext
                    .Transactions.AsNoTracking()
                    .Where(t =>
                        predictedIds.Contains(t.ID)
                        && t.Deleted == null
                        && (t.Category == null || t.Category == "")
                        && t.Account!.UserID == userGuid
                        && t.Account.Deleted == null
                        && !t.Account.HideTransactions
                        && !t.Account.HideAccount
                    )
                    .Select(t => t.ID)
                    .ToListAsync()
            ).ToHashSet();

            var updates = predictions.Where(p => eligibleIds.Contains(p.ID)).ToList();
            if (updates.Count > 0)
            {
                await UpdateTransactionsAsync(userGuid, updates);
            }
            return updates.Count;
        }
    }

    /// <inheritdoc />
    public async Task UpdateTransactionsAsync(
        Guid userGuid,
        IEnumerable<ITransactionUpdateRequest> requests,
        bool deferSave = false
    )
    {
        await using var notificationScope = deferSave
            ? null
            : await notificationActivityService.BeginAsync(userGuid);
        var userData = await GetCurrentUserAsync(userGuid);
        var removedTagIds = new HashSet<Guid>();
        foreach (var request in requests)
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
        await using var notificationScope = deferSave
            ? null
            : await notificationActivityService.BeginAsync(userGuid);
        var userData = await GetCurrentUserAsync(userGuid);
        var removedTagIds = new HashSet<Guid>();

        var uniqueTransactionIds = transactionIds.Distinct().ToList();
        var linksToRemove = new HashSet<TransactionLink>();
        foreach (var transactionId in uniqueTransactionIds)
        {
            var transaction = GetTransactionByID(userData, transactionId);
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
            await userDataContext.SaveChangesAsync();
        }
    }

    /// <inheritdoc />
    public async Task RestoreTransactionsAsync(
        Guid userGuid,
        IEnumerable<Guid> transactionIds,
        bool deferSave = false
    )
    {
        await using var notificationScope = deferSave
            ? null
            : await notificationActivityService.BeginAsync(userGuid);
        var userData = await GetCurrentUserAsync(userGuid);

        var uniqueTransactionIds = transactionIds.Distinct().ToList();
        foreach (var transactionId in uniqueTransactionIds)
        {
            var transaction = GetTransactionByID(userData, transactionId);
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
            await userDataContext.SaveChangesAsync();
        }
    }

    /// <inheritdoc />
    public async Task SplitTransactionAsync(
        Guid userGuid,
        ITransactionSplitRequest transactionSplitRequest
    )
    {
        await using var notificationScope = await notificationActivityService.BeginAsync(userGuid);
        var userData = await GetCurrentUserAsync(userGuid);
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

    /// <inheritdoc />
    public async Task<IReadOnlyList<ITransactionResponse>> ReadTransactionLinkCandidatesAsync(
        Guid userGuid,
        Guid transactionID,
        int dateWindowDays = DefaultLinkCandidateDateWindowDays
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var transaction = GetTransactionByID(userData, transactionID);

        if (transaction.Deleted != null || transaction.Account?.Deleted != null)
        {
            throw new BudgetBoardServiceException(responseLocalizer["TransactionLinkDeletedError"]);
        }

        var linkedTransactionIDs = await userDataContext
            .TransactionLinks.Select(link => link.SourceTransactionID)
            .Concat(userDataContext.TransactionLinks.Select(link => link.TargetTransactionID))
            .ToHashSetAsync();

        if (linkedTransactionIDs.Contains(transaction.ID))
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionAlreadyLinkedError"]
            );
        }

        var boundedDateWindow = Math.Clamp(dateWindowDays, 0, 365);
        return userData
            .Accounts.SelectMany(account => account.Transactions)
            .Where(candidate =>
                candidate.ID != transaction.ID
                && candidate.Deleted == null
                && candidate.Account?.Deleted == null
                && AreOppositeAmounts(transaction.Amount, candidate.Amount)
                && Math.Abs(candidate.Date.DayNumber - transaction.Date.DayNumber)
                    <= boundedDateWindow
                && !linkedTransactionIDs.Contains(candidate.ID)
            )
            .OrderBy(candidate => Math.Abs(candidate.Date.DayNumber - transaction.Date.DayNumber))
            .ThenBy(candidate => candidate.Account!.Name)
            .ThenBy(candidate => candidate.MerchantName)
            .ThenBy(candidate => candidate.ID)
            .Select(candidate => (ITransactionResponse)new TransactionResponse(candidate))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ITransactionResponse>> LinkTransactionsAsync(
        Guid userGuid,
        ITransactionLinkRequest request
    )
    {
        await using var notificationScope = await notificationActivityService.BeginAsync(userGuid);
        var userData = await GetCurrentUserAsync(userGuid);
        var sourceTransaction = GetTransactionByID(userData, request.TransactionID);
        var targetTransaction = GetTransactionByID(userData, request.LinkedTransactionID);
        return await LinkTransactionsAsync(
            userData,
            sourceTransaction,
            targetTransaction,
            false,
            request.DateWindowDays
        );
    }

    private async Task<IReadOnlyList<ITransactionResponse>> LinkTransactionsAsync(
        ApplicationUser userData,
        Transaction sourceTransaction,
        Transaction targetTransaction,
        bool deferSave,
        int dateWindowDays = DefaultLinkCandidateDateWindowDays
    )
    {
        await EnsureTransactionsCanBeLinkedAsync(
            sourceTransaction,
            targetTransaction,
            dateWindowDays
        );

        await notificationActivityService.TrackBudgetMonthAsync(
            userData.Id,
            sourceTransaction.Date
        );
        await notificationActivityService.TrackBudgetMonthAsync(
            userData.Id,
            targetTransaction.Date
        );

        ShareCategory(sourceTransaction, targetTransaction);
        MoveToEarlierDate(sourceTransaction, targetTransaction);

        var link = new TransactionLink
        {
            SourceTransactionID = sourceTransaction.ID,
            SourceTransaction = sourceTransaction,
            TargetTransactionID = targetTransaction.ID,
            TargetTransaction = targetTransaction,
        };
        sourceTransaction.SourceTransactionLink = link;
        targetTransaction.TargetTransactionLink = link;
        userDataContext.TransactionLinks.Add(link);

        // A transfer can be recurring too. Keep existing associations and look for new ones, since
        // the category and date may have changed.
        await recurringRuleService.MatchUpdatedTransactionAsync(
            userData.Id,
            sourceTransaction,
            true
        );
        await recurringRuleService.MatchUpdatedTransactionAsync(
            userData.Id,
            targetTransaction,
            true
        );

        if (!deferSave)
        {
            await SaveTransactionLinkAsync();
        }

        return
        [
            new TransactionResponse(sourceTransaction),
            new TransactionResponse(targetTransaction),
        ];
    }

    private async Task EnsureTransactionsCanBeLinkedAsync(
        Transaction sourceTransaction,
        Transaction targetTransaction,
        int dateWindowDays
    )
    {
        if (sourceTransaction.ID == targetTransaction.ID)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionLinkSameTransactionError"]
            );
        }

        if (
            sourceTransaction.Deleted != null
            || targetTransaction.Deleted != null
            || sourceTransaction.Account?.Deleted != null
            || targetTransaction.Account?.Deleted != null
        )
        {
            throw new BudgetBoardServiceException(responseLocalizer["TransactionLinkDeletedError"]);
        }

        if (!AreOppositeAmounts(sourceTransaction.Amount, targetTransaction.Amount))
        {
            throw new BudgetBoardServiceException(responseLocalizer["TransactionLinkAmountsError"]);
        }

        if (
            Math.Abs(sourceTransaction.Date.DayNumber - targetTransaction.Date.DayNumber)
            > Math.Clamp(dateWindowDays, 0, 365)
        )
        {
            throw new BudgetBoardServiceException(responseLocalizer["TransactionLinkDateError"]);
        }

        if (
            await HasTransactionLinkAsync(sourceTransaction.ID)
            || await HasTransactionLinkAsync(targetTransaction.ID)
        )
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionAlreadyLinkedError"]
            );
        }
    }

    /// <summary>
    /// Gives both sides the category of whichever has one, or marks them as a transfer.
    /// </summary>
    private static void ShareCategory(Transaction source, Transaction target)
    {
        var categorized =
            !string.IsNullOrWhiteSpace(source.Category) ? source
            : !string.IsNullOrWhiteSpace(target.Category) ? target
            : null;
        var category = categorized?.Category ?? TransferCategory;
        var subcategory = categorized?.Subcategory;

        source.Category = category;
        source.Subcategory = subcategory;
        target.Category = category;
        target.Subcategory = subcategory;
    }

    private void MoveToEarlierDate(Transaction source, Transaction target)
    {
        var linkDate = source.Date <= target.Date ? source.Date : target.Date;
        MoveToDate(source, linkDate);
        MoveToDate(target, linkDate);
    }

    private void MoveToDate(Transaction transaction, DateOnly date)
    {
        if (transaction.Date != date && transaction.Account!.Source == AccountSource.Manual)
        {
            SubtractAmountFromBalances(transaction, transaction.Amount, transaction.Date);
            CreateBalanceForDateIfNotExists(transaction.Account, date);
            AddAmountToBalances(transaction, transaction.Amount, date);
        }

        transaction.Date = date;
    }

    private async Task SaveTransactionLinkAsync()
    {
        try
        {
            await userDataContext.SaveChangesAsync();
        }
        catch (DbUpdateException exception)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionAlreadyLinkedError"],
                exception
            );
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ITransactionResponse>> UnlinkTransactionAsync(
        Guid userGuid,
        Guid transactionID
    )
    {
        await using var notificationScope = await notificationActivityService.BeginAsync(userGuid);
        var userData = await GetCurrentUserAsync(userGuid);
        var transaction = GetTransactionByID(userData, transactionID);
        var link =
            await userDataContext
                .TransactionLinks.AsNoTracking()
                .Where(link =>
                    link.SourceTransactionID == transactionID
                    || link.TargetTransactionID == transactionID
                )
                .Select(link => new { link.SourceTransactionID, link.TargetTransactionID })
                .FirstOrDefaultAsync()
            ?? throw new BudgetBoardServiceException(
                responseLocalizer["TransactionNotLinkedError"]
            );
        var linkedTransaction = GetTransactionByID(
            userData,
            link.SourceTransactionID == transactionID
                ? link.TargetTransactionID
                : link.SourceTransactionID
        );

        if (userDataContext.Database.IsRelational())
        {
            await userDataContext
                .TransactionLinks.Where(transactionLink =>
                    transactionLink.SourceTransactionID == transactionID
                    || transactionLink.TargetTransactionID == transactionID
                )
                .ExecuteDeleteAsync();
        }
        else
        {
            var trackedLinks = await userDataContext
                .TransactionLinks.Where(transactionLink =>
                    transactionLink.SourceTransactionID == transactionID
                    || transactionLink.TargetTransactionID == transactionID
                )
                .ToListAsync();
            userDataContext.TransactionLinks.RemoveRange(trackedLinks);
            await userDataContext.SaveChangesAsync();
        }

        transaction.SourceTransactionLink = null;
        transaction.TargetTransactionLink = null;
        linkedTransaction.SourceTransactionLink = null;
        linkedTransaction.TargetTransactionLink = null;

        foreach (var entry in userDataContext.ChangeTracker.Entries<TransactionLink>())
        {
            entry.State = EntityState.Detached;
        }

        return [new TransactionResponse(transaction), new TransactionResponse(linkedTransaction)];
    }

    /// <inheritdoc />
    public async Task ImportTransactionsAsync(Guid userGuid, ITransactionImportRequest request)
    {
        await using var notificationScope = await notificationActivityService.BeginAsync(userGuid);
        var userData = await GetCurrentUserAsync(userGuid);
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        var transactionIds = userData
            .Accounts.SelectMany(account => account.Transactions)
            .Select(transaction => transaction.ID)
            .ToHashSet();
        var createdTransactions = new List<Transaction>();

        foreach (var transaction in request.Transactions)
        {
            if (transaction.ID is Guid transactionID && !transactionIds.Add(transactionID))
            {
                continue;
            }

            var accountId = request
                .AccountNameToIDMap.FirstOrDefault(a =>
                    a.AccountName.Equals(transaction.Account, StringComparison.OrdinalIgnoreCase)
                )
                ?.AccountID;
            var account = GetAccountByID(userData, accountId ?? Guid.Empty);

            var newTransaction = new TransactionCreateRequest
            {
                SyncID = string.Empty,
                Amount = transaction.Amount ?? 0,
                Date = transaction.Date ?? nowProvider.Today,
                MerchantName = transaction.MerchantName,
                Notes = transaction.Notes ?? string.Empty,
                Source = EnumText<TransactionSource>.From(TransactionSource.Manual),
                AccountID = account.ID,
            };

            var matchedCategory = allCategories.FirstOrDefault(c =>
                c.Value.Equals(transaction.Category, StringComparison.OrdinalIgnoreCase)
            );
            string coercedCategoryValue = matchedCategory?.Value ?? string.Empty;

            (newTransaction.Category, newTransaction.Subcategory) =
                TransactionCategoriesHelpers.GetFullCategory(coercedCategoryValue, allCategories);

            createdTransactions.Add(
                await CreateTransactionAsync(userData, newTransaction, true, transaction.ID)
            );
        }

        await userDataContext.SaveChangesAsync();
        foreach (var transaction in createdTransactions)
        {
            await notificationActivityService.TrackTransactionCreatedAsync(
                userData.Id,
                transaction
            );
        }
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
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Transactions)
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

    private static TransactionLink? GetTransactionLink(Transaction transaction)
    {
        return transaction.SourceTransactionLink ?? transaction.TargetTransactionLink;
    }

    private static Transaction? GetLinkedTransaction(Transaction transaction)
    {
        return transaction.SourceTransactionLink?.TargetTransaction
            ?? transaction.TargetTransactionLink?.SourceTransaction;
    }

    private Task<bool> HasTransactionLinkAsync(Guid transactionID)
    {
        return userDataContext.TransactionLinks.AnyAsync(link =>
            link.SourceTransactionID == transactionID || link.TargetTransactionID == transactionID
        );
    }

    private static bool AreOppositeAmounts(decimal firstAmount, decimal secondAmount)
    {
        return firstAmount == -secondAmount;
    }

    private static void SubtractAmountFromBalances(
        Transaction transaction,
        decimal amount,
        DateOnly date
    )
    {
        var balancesAfterDate = transaction.Account!.Balances.Where(b => b.Date >= date);
        balancesAfterDate.ToList().ForEach(balance => balance.Amount -= amount);
    }

    private static void AddAmountToBalances(Transaction transaction, decimal amount, DateOnly date)
    {
        var balancesAfterDate = transaction.Account!.Balances.Where(b => b.Date >= date);
        balancesAfterDate.ToList().ForEach(balance => balance.Amount += amount);
    }

    private void CreateBalanceForDateIfNotExists(Account account, DateOnly date)
    {
        var existingBalance = account.Balances.FirstOrDefault(b => b.Date == date);
        if (existingBalance == null)
        {
            var precedingBalance = account
                .Balances.Where(b => b.Date < date)
                .OrderByDescending(b => b.Date)
                .FirstOrDefault();

            var newBalance = new Balance
            {
                Amount = precedingBalance?.Amount ?? 0,
                Date = date,
                AccountID = account.ID,
            };

            userDataContext.Balances.Add(newBalance);
        }
    }
}
