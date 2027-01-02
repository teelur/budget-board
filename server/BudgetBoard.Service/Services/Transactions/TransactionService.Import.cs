using System.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;

namespace BudgetBoard.Service;

public partial class TransactionService
{
    /// <inheritdoc />
    public async Task ImportTransactionsAsync(Guid userGuid, ITransactionImportRequest request)
    {
        await using var notificationScope = await notificationActivityService.BeginAsync(userGuid);
        await BalanceLock.RunAsync(
            userDataContext,
            userGuid,
            () => ImportRowsAsync(userGuid, request)
        );
    }

    private async Task ImportRowsAsync(Guid userGuid, ITransactionImportRequest request)
    {
        // Only the transactions already saved under the imported IDs matter, to skip them.
        var importedIds = request.Transactions.Select(t => t.ID).OfType<Guid>().ToList();
        var userData = await GetCurrentUserAsync(userGuid, importedIds);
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
}
