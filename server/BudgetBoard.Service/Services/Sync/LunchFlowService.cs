using System.Globalization;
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

/// <inheritdoc />
public class LunchFlowService(
    IHttpClientFactory clientFactory,
    UserDataContext userDataContext,
    ILogger<ILunchFlowService> logger,
    INowProvider nowProvider,
    IAccountService accountService,
    ITransactionService transactionService,
    IBalanceService balanceService,
    ILunchFlowAccountService lunchFlowAccountService,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : ILunchFlowService
{
    const string LunchFlowBaseUrl = "https://www.lunchflow.app/api/v1";
    const string LunchFlowAccountsEndpoint = "/accounts";
    const string LunchFlowTransactionsEndpoint = "/transactions";
    const string LunchFlowBalancesEndpoint = "/balance";

    private static readonly JsonSerializerOptions s_readOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <inheritdoc />
    public async Task ConfigureApiKeyAsync(Guid userGuid, string apiKey)
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            logger.LogError("{LogMessage}", logLocalizer["LunchFlowApiKeyMissingErrorLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["LunchFlowApiKeyMissingError"]);
        }

        var userData = await GetCurrentUserAsync(userGuid);

        var requestUrl = LunchFlowBaseUrl + LunchFlowAccountsEndpoint;
        using var response = await TrySendQueryAsync(requestUrl, apiKey);
        if (response == null)
        {
            throw new BudgetBoardServiceException(responseLocalizer["LunchFlowApiKeyRequestError"]);
        }

        if (!response.IsSuccessStatusCode)
        {
            logger.LogError(
                "{LogMessage}",
                logLocalizer["LunchFlowApiKeyConfigurationErrorLog", response.StatusCode]
            );
            throw new BudgetBoardServiceException(
                responseLocalizer["LunchFlowApiKeyConfigurationError", response.StatusCode]
            );
        }

        userData.LunchFlowApiKey = apiKey;

        userDataContext.ApplicationUsers.Update(userData);
        await userDataContext.SaveChangesAsync();

        await RefreshAccountsAsync(userData.Id);
    }

    /// <inheritdoc />
    public async Task RemoveApiKeyAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);

        userData.LunchFlowApiKey = string.Empty;

        userDataContext.Update(userData);
        await userDataContext.SaveChangesAsync();

        await RemoveLunchFlowDataAsync(userGuid);
    }

    /// <inheritdoc />
    public async Task<IList<string>> RefreshAccountsAsync(Guid userGuid)
    {
        var errors = new List<string>();
        var userData = await GetCurrentUserAsync(userGuid);

        if (string.IsNullOrEmpty(userData.LunchFlowApiKey))
        {
            logger.LogError("{LogMessage}", logLocalizer["LunchFlowApiKeyMissingErrorLog"]);
            errors.Add(responseLocalizer["LunchFlowApiKeyMissingError"]);
            return errors;
        }

        var lunchFlowData = await GetLunchFlowAccountsDataAsync(userData.LunchFlowApiKey);
        if (lunchFlowData == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["LunchFlowAccountDataRetrievalErrorLog"]);
            errors.Add(responseLocalizer["LunchFlowAccountDataRetrievalError"]);
            return errors;
        }

        errors.AddRange(await RefreshLunchFlowAccountsAsync(userData, lunchFlowData.Accounts));
        return errors;
    }

    /// <inheritdoc />
    public async Task<IList<string>> SyncTransactionHistoryAsync(Guid userGuid)
    {
        var errors = new List<string>();

        errors.AddRange(await SyncTransactionsAsync(userGuid));
        errors.AddRange(await SyncBalancesAsync(userGuid));

        return errors;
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
                    .Include(u => u.LunchFlowAccounts)
                    .ThenInclude(a => a.LinkedAccount);

                return withTransactions
                    ? query.Include(u => u.Accounts).ThenInclude(a => a.Transactions)
                    : query;
            }
        );
    }

    private async Task<List<string>> RemoveLunchFlowDataAsync(Guid userGuid)
    {
        List<string> errors = [];
        var userData = await GetCurrentUserAsync(userGuid);

        foreach (var lunchFlowAccount in userData.LunchFlowAccounts.ToList())
        {
            var linkedAccount = userData.Accounts.SingleOrDefault(a =>
                a.ID == lunchFlowAccount.LinkedAccountId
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

            await lunchFlowAccountService.DeleteLunchFlowAccountAsync(
                userData.Id,
                lunchFlowAccount.ID
            );
        }

        return errors;
    }

    /// <returns>The response, or null if the request could not be made or got no reply.</returns>
    private async Task<HttpResponseMessage?> TrySendQueryAsync(string uri, string apiKey)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Add("x-api-key", apiKey);

            var client = clientFactory.CreateClient();
            return await client.SendAsync(request);
        }
        // A timeout surfaces as a canceled task, and a malformed API key as a format error.
        catch (Exception ex)
            when (ex is HttpRequestException or TaskCanceledException or FormatException)
        {
            // Only the type is logged, since a format error can quote the API key.
            logger.LogError(
                "{LogMessage}",
                logLocalizer["LunchFlowRequestErrorLog", ex.GetType().Name]
            );
            return null;
        }
    }

    /// <returns>The data, or null if LunchFlow did not return it.</returns>
    private async Task<TData?> GetLunchFlowDataAsync<TData>(string uri, string apiKey)
        where TData : class
    {
        using var response = await TrySendQueryAsync(uri, apiKey);
        if (response == null)
        {
            return null;
        }

        // An error body can deserialize as an empty result, which would hide the failure.
        if (!response.IsSuccessStatusCode)
        {
            logger.LogError(
                "{LogMessage}",
                logLocalizer["LunchFlowRequestStatusErrorLog", (int)response.StatusCode]
            );
            return null;
        }

        var jsonString = await response.Content.ReadAsStringAsync();

        try
        {
            return JsonSerializer.Deserialize<TData>(jsonString, s_readOptions);
        }
        catch (JsonException jex)
        {
            logger.LogError(
                jex,
                "{LogMessage}",
                logLocalizer["LunchFlowDeserializationErrorLog", jex.Message]
            );
            return null;
        }
    }

    private async Task<ILunchFlowAccountsData?> GetLunchFlowAccountsDataAsync(string apiKey)
    {
        var requestUrl = LunchFlowBaseUrl + LunchFlowAccountsEndpoint;
        return await GetLunchFlowDataAsync<LunchFlowAccountsData>(requestUrl, apiKey);
    }

    private async Task<List<string>> RefreshLunchFlowAccountsAsync(
        ApplicationUser userData,
        IEnumerable<ILunchFlowAccountData> lunchFlowAccounts
    )
    {
        List<string> errors = [];

        foreach (var lunchFlowAccount in lunchFlowAccounts)
        {
            var existingAccount = userData.LunchFlowAccounts.FirstOrDefault(a =>
                a.SyncID == lunchFlowAccount.ID
            );

            var lunchFlowAccountBalancesData = await GetLunchFlowBalancesDataAsync(
                userData.LunchFlowApiKey,
                lunchFlowAccount.ID
            );
            if (
                lunchFlowAccountBalancesData == null
                || lunchFlowAccountBalancesData.Balance == null
            )
            {
                logger.LogError(
                    "{LogMessage}",
                    logLocalizer["LunchFlowBalanceDataRetrievalErrorLog", lunchFlowAccount.ID]
                );
                errors.Add(
                    responseLocalizer["LunchFlowBalanceDataRetrievalError", lunchFlowAccount.ID]
                );
                continue;
            }

            if (existingAccount == null)
            {
                await lunchFlowAccountService.CreateLunchFlowAccountAsync(
                    userData.Id,
                    new LunchFlowAccountCreateRequest
                    {
                        SyncID = lunchFlowAccount.ID,
                        Name = lunchFlowAccount.Name,
                        InstitutionName = lunchFlowAccount.InstitutionName,
                        InstitutionLogo = lunchFlowAccount.InstitutionLogo,
                        Provider = lunchFlowAccount.Provider,
                        Currency = lunchFlowAccount.Currency,
                        Status = lunchFlowAccount.Status,
                        Balance = lunchFlowAccountBalancesData.Balance.Amount,
                        BalanceDate = (int)((DateTimeOffset)nowProvider.UtcNow).ToUnixTimeSeconds(),
                    }
                );
            }
            else
            {
                await lunchFlowAccountService.UpdateLunchFlowAccountAsync(
                    userData.Id,
                    new LunchFlowAccountUpdateRequest
                    {
                        ID = existingAccount.ID,
                        Name = lunchFlowAccount.Name,
                        InstitutionName = lunchFlowAccount.InstitutionName,
                        InstitutionLogo = lunchFlowAccount.InstitutionLogo,
                        Provider = lunchFlowAccount.Provider,
                        Currency = lunchFlowAccount.Currency,
                        Status = lunchFlowAccount.Status,
                        Balance = lunchFlowAccountBalancesData.Balance.Amount,
                        BalanceDate = nowProvider.UtcNow,
                    }
                );
            }
        }

        return errors;
    }

    private async Task<ILunchFlowTransactionsData?> GetLunchFlowTransactionsDataAsync(
        string apiKey,
        string accountId
    )
    {
        var requestUrl =
            LunchFlowBaseUrl
            + LunchFlowAccountsEndpoint
            + $"/{accountId}"
            + LunchFlowTransactionsEndpoint;
        return await GetLunchFlowDataAsync<LunchFlowTransactionsData>(requestUrl, apiKey);
    }

    private async Task<IList<string>> SyncTransactionsAsync(Guid userGuid)
    {
        var errors = new List<string>();
        var userData = await GetCurrentUserAsync(userGuid, withTransactions: true);

        if (string.IsNullOrEmpty(userData.LunchFlowApiKey))
        {
            logger.LogError("{LogMessage}", logLocalizer["LunchFlowApiKeyMissingErrorLog"]);
            errors.Add(responseLocalizer["LunchFlowApiKeyMissingError"]);
            return errors;
        }

        var lunchFlowAccounts = userData.LunchFlowAccounts.Where(a => a.LinkedAccountId != null);
        foreach (var lunchFlowAccount in lunchFlowAccounts)
        {
            try
            {
                errors.AddRange(await SyncAccountTransactionsAsync(userData, lunchFlowAccount));
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "{LogMessage}",
                    logLocalizer[
                        "LunchFlowAccountSyncExceptionLog",
                        lunchFlowAccount.SyncID,
                        ex.Message
                    ]
                );
                errors.Add(
                    responseLocalizer["LunchFlowAccountSyncException", lunchFlowAccount.SyncID]
                );
            }
        }

        return errors;
    }

    /// <returns>The errors to show the user, if the account could not be synced.</returns>
    private async Task<IList<string>> SyncAccountTransactionsAsync(
        ApplicationUser userData,
        LunchFlowAccount lunchFlowAccount
    )
    {
        var lunchFlowTransactionsData = await GetLunchFlowTransactionsDataAsync(
            userData.LunchFlowApiKey!,
            lunchFlowAccount.SyncID
        );
        if (lunchFlowTransactionsData == null)
        {
            logger.LogError(
                "{LogMessage}",
                logLocalizer["LunchFlowTransactionDataRetrievalErrorLog", lunchFlowAccount.SyncID]
            );
            return
            [
                responseLocalizer[
                    "LunchFlowTransactionDataRetrievalError",
                    lunchFlowAccount.SyncID
                ],
            ];
        }

        var userAccount = userData.Accounts.FirstOrDefault(a =>
            a.ID == lunchFlowAccount.LinkedAccountId!.Value
        );
        if (userAccount == null)
        {
            logger.LogError(
                "{LogMessage}",
                logLocalizer[
                    "LunchFlowLinkedAccountNotFoundForSyncErrorLog",
                    lunchFlowAccount.SyncID
                ]
            );
            return
            [
                responseLocalizer[
                    "LunchFlowLinkedAccountNotFoundForSyncError",
                    lunchFlowAccount.SyncID
                ],
            ];
        }

        // Updated as transactions are created, since a response can repeat one.
        var syncedIds = userAccount.Transactions.Select(t => t.SyncID).ToHashSet();

        // SyncStartDate allows the user to specify a date from which to start syncing transactions.
        // If it is unset, all transactions will be synced.
        var transactionsToSync = lunchFlowTransactionsData.Transactions.Where(t =>
            !lunchFlowAccount.SyncStartDate.HasValue
            || DateOnly.Parse(t.Date, CultureInfo.InvariantCulture)
                >= lunchFlowAccount.SyncStartDate.Value
        );

        foreach (var transaction in transactionsToSync)
        {
            if (transaction.ID != null && syncedIds.Contains(transaction.ID))
            {
                continue;
            }

            await transactionService.CreateTransactionAsync(
                userData,
                new TransactionCreateRequest
                {
                    AccountID = userAccount.ID,
                    SyncID = transaction.ID,
                    Amount = transaction.Amount,
                    Date = DateOnly.Parse(transaction.Date, CultureInfo.InvariantCulture),
                    MerchantName = transaction.Merchant,
                    Source = EnumText<TransactionSource>.From(TransactionSource.LunchFlow),
                }
            );

            // Without an ID there is nothing to tell transactions apart by.
            if (!string.IsNullOrEmpty(transaction.ID))
            {
                syncedIds.Add(transaction.ID);
            }
        }

        return [];
    }

    private async Task<ILunchFlowBalancesData?> GetLunchFlowBalancesDataAsync(
        string apiKey,
        string accountId
    )
    {
        var requestUrl =
            LunchFlowBaseUrl
            + LunchFlowAccountsEndpoint
            + $"/{accountId}"
            + LunchFlowBalancesEndpoint;
        return await GetLunchFlowDataAsync<LunchFlowBalancesData>(requestUrl, apiKey);
    }

    private async Task<IList<string>> SyncBalancesAsync(Guid userGuid)
    {
        var errors = new List<string>();
        var userData = await GetCurrentUserAsync(userGuid);

        if (string.IsNullOrEmpty(userData.LunchFlowApiKey))
        {
            logger.LogError("{LogMessage}", logLocalizer["LunchFlowApiKeyMissingErrorLog"]);
            errors.Add(responseLocalizer["LunchFlowApiKeyMissingError"]);
            return errors;
        }

        var lunchFlowAccounts = userData.LunchFlowAccounts.Where(a => a.LinkedAccountId != null);
        foreach (var lunchFlowAccount in lunchFlowAccounts)
        {
            try
            {
                var lunchFlowBalancesData = await GetLunchFlowBalancesDataAsync(
                    userData.LunchFlowApiKey,
                    lunchFlowAccount.SyncID
                );
                if (lunchFlowBalancesData == null || lunchFlowBalancesData.Balance == null)
                {
                    logger.LogError(
                        "{LogMessage}",
                        logLocalizer[
                            "LunchFlowBalanceDataRetrievalErrorLog",
                            lunchFlowAccount.SyncID
                        ]
                    );
                    errors.Add(
                        responseLocalizer[
                            "LunchFlowBalanceDataRetrievalError",
                            lunchFlowAccount.SyncID
                        ]
                    );
                    continue;
                }

                var error = await SyncHelpers.SyncBalance(
                    userData,
                    new BalanceCreateRequest
                    {
                        AccountID = lunchFlowAccount.LinkedAccountId!.Value,
                        Amount = lunchFlowBalancesData.Balance.Amount,
                        Date = DateOnly.FromDateTime(nowProvider.Now),
                    },
                    balanceService
                );
                if (error.HasValue)
                {
                    errors.Add(
                        responseLocalizer[error.Value.ErrorKey, [.. error.Value.ErrorParams]]
                    );
                }
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "{LogMessage}",
                    logLocalizer[
                        "LunchFlowAccountSyncExceptionLog",
                        lunchFlowAccount.SyncID,
                        ex.Message
                    ]
                );
                errors.Add(
                    responseLocalizer["LunchFlowAccountSyncException", lunchFlowAccount.SyncID]
                );
            }
        }

        return errors;
    }
}
