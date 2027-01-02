using System.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using Microsoft.EntityFrameworkCore;

namespace BudgetBoard.Service;

public partial class TransactionService
{
    private const int DefaultLinkCandidateDateWindowDays = 3;
    private const string TransferCategory = "Transfer";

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
        return await BalanceLock.RunAsync(
            userDataContext,
            userGuid,
            () => LinkByIdAsync(userGuid, request)
        );
    }

    private async Task<IReadOnlyList<ITransactionResponse>> LinkByIdAsync(
        Guid userGuid,
        ITransactionLinkRequest request
    )
    {
        var userData = await GetCurrentUserAsync(
            userGuid,
            [request.TransactionID, request.LinkedTransactionID]
        );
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
        var userData = await GetCurrentUserAsync(userGuid, [transactionID]);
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
}
