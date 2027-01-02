using System.Text.Json;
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

public partial class SimpleFinService(
    IHttpClientFactory clientFactory,
    UserDataContext userDataContext,
    ILogger<ISimpleFinService> logger,
    INowProvider nowProvider,
    IAccountService accountService,
    ITransactionService transactionService,
    IBalanceService balanceService,
    ISimpleFinOrganizationService simpleFinOrganizationService,
    ISimpleFinAccountService simpleFinAccountService,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : ISimpleFinService
{
    private const int MAX_SYNC_LOOKBACK_UNIX = 7689600; // 89 days
    private const long UNIX_MONTH = 2629743;
    private const long UNIX_WEEK = 604800;

    public const string ClientName = "SimpleFin";

    // Caps SimpleFIN responses so a misbehaving endpoint cannot exhaust server memory.
    public const long MaxResponseContentBufferSize = 32 * 1024 * 1024;

    private static readonly JsonSerializerOptions s_readOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <inheritdoc />
    public async Task ConfigureAccessTokenAsync(Guid userGuid, string setupToken)
    {
        var userData = await GetCurrentUserAsync(userGuid);

        var decodeAccessTokenResponse = await DecodeAccessToken(setupToken);
        if (!decodeAccessTokenResponse.IsSuccessStatusCode)
        {
            logger.LogError("{LogMessage}", logLocalizer["SimpleFinDecodeTokenErrorLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["SimpleFinDecodeTokenError"]);
        }

        var accessToken = await decodeAccessTokenResponse.Content.ReadAsStringAsync();

        if (!IsValidAccessUrl(accessToken) || !await IsAccessTokenValid(accessToken))
        {
            logger.LogError("{LogMessage}", logLocalizer["SimpleFinInvalidAccessTokenLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["SimpleFinInvalidAccessTokenError"]
            );
        }

        userData.SimpleFinAccessToken = accessToken;

        userDataContext.Update(userData);
        await userDataContext.SaveChangesAsync();

        await RefreshAccountsAsync(userData.Id);
    }

    /// <inheritdoc />
    public async Task<IList<string>> RefreshAccountsAsync(Guid userGuid)
    {
        var errors = new List<string>();
        var userData = await GetCurrentUserAsync(userGuid);

        try
        {
            var simpleFinData = await GetSimpleFinAccountsDataAsync(
                userData.SimpleFinAccessToken,
                null,
                false,
                logLocalizer["SimpleFinAccountRefreshOperation"].Value
            );
            if (simpleFinData == null)
            {
                logger.LogError("{LogMessage}", logLocalizer["SimpleFinDataNotFoundLog"]);
                return [responseLocalizer["SimpleFinDataNotFoundError"]];
            }

            errors.AddRange(simpleFinData.Errors);

            if (simpleFinData.Accounts.Any())
            {
                errors.AddRange(
                    await RefreshSimpleFinAccountsAsync(userData, simpleFinData.Accounts)
                );
            }

            return errors;
        }
        catch (BudgetBoardServiceException bbex)
        {
            return [bbex.Message];
        }
    }

    /// <inheritdoc />
    public async Task RemoveAccessTokenAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);

        userData.SimpleFinAccessToken = string.Empty;

        userDataContext.Update(userData);
        await userDataContext.SaveChangesAsync();

        await RemoveSimpleFinDataAsync(userGuid);
    }

    /// <inheritdoc />
    public async Task<IList<string>> SyncTransactionHistoryAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid, withTransactions: true);

        logger.LogInformation("{LogMessage}", logLocalizer["SimpleFinTokenConfiguredLog"]);

        // Deleted accounts do not get updated during sync.
        long earliestBalanceTimestamp = GetOldestLastSyncTimestamp(
            userData.SimpleFinAccounts.Where(a =>
                a.LinkedAccountId != null && IsActiveLinkedAccount(userData, a)
            )
        );

        long syncStartDate = GetSyncStartDate(
            userData.UserSettings?.ForceSyncLookbackMonths ?? 0,
            earliestBalanceTimestamp
        );

        logger.LogInformation(
            "{LogMessage}",
            logLocalizer[
                "SimpleFinSyncingTransactionsLog",
                DateTimeOffset.FromUnixTimeSeconds(syncStartDate).UtcDateTime,
                syncStartDate
            ]
        );

        try
        {
            var simpleFinData = await GetSimpleFinAccountsDataAsync(
                userData.SimpleFinAccessToken,
                syncStartDate,
                true,
                logLocalizer["SimpleFinTransactionHistoryOperation"].Value
            );
            if (simpleFinData == null)
            {
                logger.LogError("{LogMessage}", logLocalizer["SimpleFinDataNotFoundLog"]);
                return [responseLocalizer["SimpleFinDataNotFoundError"]];
            }

            List<string> errors = [.. simpleFinData.Errors];

            errors.AddRange(await SyncAccountsAsync(userData, simpleFinData.Accounts));

            userDataContext.Update(userData);
            await userDataContext.SaveChangesAsync();

            return errors;
        }
        catch (BudgetBoardServiceException bbex)
        {
            return [bbex.Message];
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "{LogMessage}",
                logLocalizer["SimpleFinDataRetrievalErrorLog", ex.Message]
            );
            return [responseLocalizer["SimpleFinDataRetrievalError"]];
        }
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
                    .Include(u => u.Institutions)
                    .Include(u => u.UserSettings)
                    .Include(u => u.SimpleFinOrganizations)
                    .ThenInclude(o => o.Accounts)
                    .Include(u => u.SimpleFinAccounts)
                    .Include(u => u.TransactionCategories);

                return withTransactions
                    ? query.Include(u => u.Accounts).ThenInclude(a => a.Transactions)
                    : query;
            }
        );
    }

    private async Task<List<string>> RemoveSimpleFinDataAsync(Guid userGuid)
    {
        List<string> errors = [];
        var userData = await GetCurrentUserAsync(userGuid);

        foreach (var simpleFinAccount in userData.SimpleFinAccounts.ToList())
        {
            var linkedAccount = userData.Accounts.SingleOrDefault(a =>
                a.ID == simpleFinAccount.LinkedAccountId
            );
            if (linkedAccount != null)
            {
                await accountService.UpdateAccountAsync(
                    userData.Id,
                    new AccountUpdateRequest
                    {
                        ID = linkedAccount.ID,
                        Source = EnumText<AccountSource>.From(AccountSource.Manual),
                    }
                );
            }

            await simpleFinAccountService.DeleteSimpleFinAccountAsync(
                userData.Id,
                simpleFinAccount.ID
            );
        }

        foreach (var simpleFinOrganization in userData.SimpleFinOrganizations.ToList())
        {
            await simpleFinOrganizationService.DeleteSimpleFinOrganizationAsync(
                userData.Id,
                simpleFinOrganization.ID
            );
        }

        return errors;
    }
}
