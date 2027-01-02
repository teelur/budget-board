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

/// <inheritdoc />
public class AccountService(
    ILogger<IAccountService> logger,
    UserDataContext userDataContext,
    IInstitutionService institutionService,
    ITransactionService transactionService,
    INowProvider nowProvider,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : IAccountService
{
    /// <inheritdoc />
    public async Task CreateAccountAsync(Guid userGuid, IAccountCreateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);

        var institution = userData.Institutions.SingleOrDefault(i => i.ID == request.InstitutionID);
        if (institution == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["InvalidInstitutionIDLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["InvalidInstitutionIDError"]);
        }

        // Creating an account under a deleted institution should restore the institution.
        institution.Deleted = null;

        var newAccount = new Account
        {
            Name = request.Name,
            Source = AccountSource.Manual,
            InstitutionID = request.InstitutionID,
            UserID = userData.Id,
        };

        userDataContext.Accounts.Add(newAccount);
        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IAccountResponse>> ReadAccountsAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var accounts = userData.Accounts.ToList();
        var today = nowProvider.Today;
        return accounts.OrderBy(a => a.Index).Select(a => new AccountResponse(a, today)).ToList();
    }

    /// <inheritdoc />
    public async Task UpdateAccountAsync(Guid userGuid, IAccountUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var account = GetAccountById(userData, request.ID);

        if (request.Name.IsSpecified && !string.IsNullOrWhiteSpace(request.Name.Value))
        {
            account.Name = request.Name.Value;
        }
        if (request.Type.IsSpecified)
        {
            account.Type = request.Type.Value ?? string.Empty;
        }
        if (request.HideTransactions.IsSpecified)
        {
            account.HideTransactions = request.HideTransactions.Value;
        }
        if (request.HideAccount.IsSpecified)
        {
            account.HideAccount = request.HideAccount.Value;
        }
        if (request.InterestRate.IsSpecified)
        {
            account.InterestRate = request.InterestRate.Value;
        }
        if (request.Source.IsSpecified)
        {
            if (!EnumText<AccountSource>.TryParse(request.Source.Value, out var source))
            {
                throw new BudgetBoardServiceException(
                    responseLocalizer["InvalidAccountSourceError"]
                );
            }
            account.Source = source;
        }

        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task DeleteAccountAsync(
        Guid userGuid,
        Guid accountGuid,
        bool deleteTransactions = false
    )
    {
        await BalanceLock.RunAsync(
            userDataContext,
            userGuid,
            () => DeleteWithTransactionsAsync(userGuid, accountGuid, deleteTransactions)
        );
    }

    private async Task DeleteWithTransactionsAsync(
        Guid userGuid,
        Guid accountGuid,
        bool deleteTransactions
    )
    {
        var userData = await GetCurrentUserAsync(userGuid, withTransactions: deleteTransactions);
        var account = GetAccountById(userData, accountGuid);

        var utcNow = nowProvider.UtcNow;
        account.Deleted = utcNow;
        account.Type = string.Empty;

        if (deleteTransactions)
        {
            await transactionService.DeleteTransactionsAsync(
                userGuid,
                account.Transactions.Select(t => t.ID),
                true
            );
        }

        if (account.Institution?.Accounts.All(a => a.IsDeleted()) ?? false)
        {
            await institutionService.DeleteInstitutionAsync(userGuid, account.Institution.ID, true);
        }

        var lunchFlowAccount = await userDataContext.LunchFlowAccounts.FirstOrDefaultAsync(a =>
            a.LinkedAccountId == accountGuid
        );
        if (lunchFlowAccount != null)
        {
            lunchFlowAccount.LinkedAccountId = null;
            lunchFlowAccount.LastSync = null;
        }

        var simpleFinAccount = await userDataContext.SimpleFinAccounts.FirstOrDefaultAsync(a =>
            a.LinkedAccountId == accountGuid
        );
        if (simpleFinAccount != null)
        {
            simpleFinAccount.LinkedAccountId = null;
            simpleFinAccount.LastSync = null;
        }

        // It's important that this gets set after we delete the transactions, since the
        // source determines whether transactions affect the account balance.
        account.Source = AccountSource.Manual;

        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task RestoreAccountAsync(
        Guid userGuid,
        Guid accountGuid,
        bool restoreTransactions = false
    )
    {
        await BalanceLock.RunAsync(
            userDataContext,
            userGuid,
            () => RestoreWithTransactionsAsync(userGuid, accountGuid, restoreTransactions)
        );
    }

    private async Task RestoreWithTransactionsAsync(
        Guid userGuid,
        Guid accountGuid,
        bool restoreTransactions
    )
    {
        var userData = await GetCurrentUserAsync(userGuid, withTransactions: restoreTransactions);
        var account = GetAccountById(userData, accountGuid);

        account.Deleted = null;
        account.Institution?.Deleted = null;

        if (restoreTransactions)
        {
            await transactionService.RestoreTransactionsAsync(
                userGuid,
                account.Transactions.Where(t => t.IsDeleted()).Select(t => t.ID),
                true
            );
        }

        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task OrderAccountsAsync(
        Guid userGuid,
        IEnumerable<IAccountIndexRequest> orderedAccounts
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);

        foreach (var orderedAccount in orderedAccounts)
        {
            var account = GetAccountById(userData, orderedAccount.ID);
            account.Index = orderedAccount.Index;
        }

        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task PermanentlyDeleteAccountAsync(Guid userGuid, Guid accountGuid)
    {
        if (userDataContext.Database.IsNpgsql())
        {
            // Do not replay a transaction whose tracked changes may already have been saved.
            await new SingleAttemptExecutionStrategy(userDataContext).ExecuteAsync(async () =>
            {
                await using var transaction =
                    await userDataContext.Database.BeginTransactionAsync();
                // Serialize hard deletes and prevent new accounts from referencing this institution.
                await userDataContext.Database.ExecuteSqlAsync(
                    $"""
                    SELECT 1 FROM "Institution" AS i
                    INNER JOIN "Account" AS a ON a."InstitutionID" = i."ID"
                    WHERE a."ID" = {accountGuid} AND a."UserID" = {userGuid}
                    FOR UPDATE OF i
                    """
                );

                await PermanentlyDeleteAccountCoreAsync(userGuid, accountGuid);
                await transaction.CommitAsync();
            });
            return;
        }

        await PermanentlyDeleteAccountCoreAsync(userGuid, accountGuid);
    }

    private async Task PermanentlyDeleteAccountCoreAsync(Guid userGuid, Guid accountGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid, withTransactions: true);
        var account = GetAccountById(userData, accountGuid);
        if (!account.IsDeleted())
        {
            logger.LogError("{LogMessage}", logLocalizer["AccountPermanentDeleteNotDeletedLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["AccountPermanentDeleteNotDeletedError"]
            );
        }

        var institution = account.Institution;
        var hasOtherAccounts =
            institution != null
            && await userDataContext.Accounts.AnyAsync(a =>
                a.InstitutionID == institution.ID && a.ID != account.ID
            );

        userDataContext.Transactions.RemoveRange(account.Transactions);
        userDataContext.Balances.RemoveRange(account.Balances);
        userDataContext.Accounts.Remove(account);
        if (institution != null && !hasOtherAccounts)
        {
            userDataContext.Institutions.Remove(institution);
        }
        await userDataContext.SaveChangesAsync();
    }

    private async Task<ApplicationUser> GetCurrentUserAsync(Guid id, bool withTransactions = false)
    {
        return await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            id,
            users =>
            {
                var query = users
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Balances)
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Institution)
                    .Include(u => u.Institutions)
                    .Include(u => u.LunchFlowAccounts)
                    .Include(u => u.SimpleFinAccounts);

                return withTransactions
                    ? query.Include(u => u.Accounts).ThenInclude(a => a.Transactions)
                    : query;
            }
        );
    }

    private Account GetAccountById(ApplicationUser userData, Guid accountId)
    {
        var account = userData.Accounts.FirstOrDefault(a => a.ID == accountId);
        if (account == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["AccountNotFoundLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["AccountNotFoundError"]);
        }

        return account;
    }
}
