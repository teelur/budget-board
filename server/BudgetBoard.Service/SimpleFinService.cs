using System.Diagnostics;
using System.Globalization;
using System.Text;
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

public class SimpleFinService(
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
        var userData = await GetCurrentUserAsync(userGuid);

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
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Balances)
                    .Include(u => u.Institutions)
                    .Include(u => u.UserSettings)
                    .Include(u => u.SimpleFinOrganizations)
                    .ThenInclude(o => o.Accounts)
                    .Include(u => u.SimpleFinAccounts)
                    .Include(u => u.TransactionCategories)
        );
    }

    private async Task<HttpResponseMessage> DecodeAccessToken(string setupToken)
    {
        // SimpleFin tokens are Base64-encoded URLs on which a POST request will
        // return the access URL for getting bank data.

        string decodedString;
        try
        {
            byte[] data = Convert.FromBase64String(setupToken);
            decodedString = Encoding.UTF8.GetString(data);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{LogMessage}", logLocalizer["SimpleFinDecodeTokenInvalidLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["SimpleFinDecodeTokenInvalidError"]
            );
        }

        try
        {
            if (
                !Uri.TryCreate(decodedString, UriKind.Absolute, out var setupUri)
                || setupUri.Scheme != Uri.UriSchemeHttps
            )
            {
                logger.LogError("{LogMessage}", logLocalizer["SimpleFinDecodeTokenInvalidLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["SimpleFinDecodeTokenInvalidError"]
                );
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, setupUri);
            var client = clientFactory.CreateClient(ClientName);
            var response = await client.SendAsync(request);

            return response;
        }
        catch (BudgetBoardServiceException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "{LogMessage}",
                logLocalizer["SimpleFinDecodeTokenRequestErrorLog", ex.Message]
            );
            throw new BudgetBoardServiceException(
                responseLocalizer["SimpleFinDecodeTokenRequestError"]
            );
        }
    }

    private async Task<bool> IsAccessTokenValid(string accessToken) =>
        (await QuerySimpleFinAccountDataAsync(accessToken, null, true)).IsSuccessStatusCode;

    private static bool IsValidAccessUrl(string accessToken) =>
        Uri.TryCreate(accessToken, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && !string.IsNullOrEmpty(uri.UserInfo);

    private SimpleFinData GetUrlCredentials(string accessToken)
    {
        try
        {
            string[] url = accessToken.Split("//");
            string[] data = url.Last().Split("@");
            if (
                url.Length != 2
                || data.Length != 2
                || string.IsNullOrWhiteSpace(data.First())
                || string.IsNullOrWhiteSpace(data.Last())
            )
            {
                throw new FormatException();
            }

            var auth = data.First();
            var baseUrl = url.First() + "//" + data.Last();

            return new SimpleFinData(auth, baseUrl);
        }
        catch (Exception)
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["SimpleFinAccessTokenParseError"]
            );
        }
    }

    private long GetOldestLastSyncTimestamp(IEnumerable<SimpleFinAccount> simpleFinAccounts)
    {
        long oldestLastSyncTimestamp = ((DateTimeOffset)nowProvider.UtcNow).ToUnixTimeSeconds();

        foreach (var account in simpleFinAccounts)
        {
            if (!account.LastSync.HasValue)
            {
                return DateTimeOffset.UnixEpoch.ToUnixTimeSeconds();
            }

            if (
                ((DateTimeOffset)account.LastSync.Value).ToUnixTimeSeconds()
                < oldestLastSyncTimestamp
            )
            {
                oldestLastSyncTimestamp = (
                    (DateTimeOffset)account.LastSync.Value
                ).ToUnixTimeSeconds();
            }
        }

        return oldestLastSyncTimestamp;
    }

    internal static bool IsActiveLinkedAccount(
        ApplicationUser userData,
        SimpleFinAccount simpleFinAccount
    )
    {
        var linkedAccount = userData.Accounts.SingleOrDefault(ua =>
            ua.ID == simpleFinAccount.LinkedAccountId.GetValueOrDefault()
        );
        return linkedAccount is null || !linkedAccount.Deleted.HasValue;
    }

    private long GetSyncStartDate(int forceSyncLookbackMonths, long earliestBalanceTimestamp)
    {
        var nowUnix = ((DateTimeOffset)nowProvider.UtcNow).ToUnixTimeSeconds();

        if (forceSyncLookbackMonths > 0)
        {
            // Cap the maximum lookback to prevent SimpleFIN from complaining.
            var forceSyncLookbackUnix = UNIX_MONTH * forceSyncLookbackMonths;
            return forceSyncLookbackUnix > MAX_SYNC_LOOKBACK_UNIX
                ? nowUnix - MAX_SYNC_LOOKBACK_UNIX
                : nowUnix - forceSyncLookbackUnix;
        }

        // SimpleFIN can lookback a maximum of 90 days (not inclusive).
        if (earliestBalanceTimestamp < nowUnix - MAX_SYNC_LOOKBACK_UNIX)
        {
            return nowUnix - MAX_SYNC_LOOKBACK_UNIX;
        }

        var oneMonthAgo = nowUnix - UNIX_MONTH;
        var lastSyncWithBuffer = earliestBalanceTimestamp - UNIX_WEEK;

        // Start date is the earlier of one month ago or last sync minus one week.
        return Math.Min(oneMonthAgo, lastSyncWithBuffer);
    }

    private async Task<ISimpleFinAccountsData?> GetSimpleFinAccountsDataAsync(
        string accessToken,
        long? startDate,
        bool includeTransactions,
        string operation
    )
    {
        var response = await QuerySimpleFinAccountDataAsync(
            accessToken,
            startDate,
            includeTransactions,
            operation
        );
        var jsonString = await response.Content.ReadAsStringAsync();

        try
        {
            var simpleFinData = JsonSerializer.Deserialize<SimpleFinAccountsData>(
                jsonString,
                s_readOptions
            );
            var errorCount = simpleFinData?.Errors.Count() ?? 0;
            if (errorCount > 0)
            {
                logger.LogWarning(
                    "{LogMessage}",
                    logLocalizer[
                        "SimpleFinErrorsReturnedLog",
                        Activity.Current?.TraceId.ToString()
                            ?? logLocalizer["SyncAttemptIdNotAvailableLog"].Value,
                        operation,
                        (int)response.StatusCode,
                        errorCount
                    ]
                );
            }

            return simpleFinData;
        }
        catch (JsonException jex)
        {
            logger.LogError(
                jex,
                "{LogMessage}",
                logLocalizer["SimpleFinDeserializationErrorLog", jex.Message]
            );
            return null;
        }
    }

    private async Task<HttpResponseMessage> QuerySimpleFinAccountDataAsync(
        string accessToken,
        long? startDate,
        bool includeTransactions,
        string? operation = null
    )
    {
        if (string.IsNullOrEmpty(accessToken))
        {
            logger.LogError("{LogMessage}", logLocalizer["SimpleFinMissingAccessTokenLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["SimpleFinMissingAccessTokenError"]
            );
        }

        try
        {
            SimpleFinData data = GetUrlCredentials(accessToken);

            var urlArgs = "?";
            if (startDate.HasValue)
            {
                urlArgs += "start-date=" + startDate.Value + "&";
            }
            if (!includeTransactions)
            {
                urlArgs += "balances-only=1";
            }
            var requestUrl = data.BaseUrl + "/accounts" + urlArgs;

            using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
            var redirectCount = 0;
            var syncAttemptId =
                Activity.Current?.TraceId.ToString()
                ?? logLocalizer["SyncAttemptIdNotAvailableLog"].Value;
            if (operation != null)
            {
                request.Options.Set(
                    PublicNetworkRedirectHandler.RedirectObserverKey,
                    (status, sameOrigin) =>
                    {
                        redirectCount++;
                        logger.LogWarning(
                            "{LogMessage}",
                            logLocalizer[
                                "SimpleFinRedirectLog",
                                syncAttemptId,
                                operation,
                                (int)status,
                                sameOrigin
                            ]
                        );
                    }
                );
            }
            var client = clientFactory.CreateClient(ClientName);
            var byteArray = Encoding.ASCII.GetBytes(data.Auth);
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue(
                    "Basic",
                    Convert.ToBase64String(byteArray)
                );

            var stopwatch = Stopwatch.StartNew();
            var response = await client.SendAsync(request);
            if (operation != null)
            {
                logger.LogInformation(
                    "{LogMessage}",
                    logLocalizer[
                        "SimpleFinRequestCompletedLog",
                        syncAttemptId,
                        operation,
                        (int)response.StatusCode,
                        stopwatch.ElapsedMilliseconds,
                        redirectCount
                    ]
                );
            }
            return response;
        }
        catch (BudgetBoardServiceException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "{LogMessage}",
                logLocalizer["SimpleFinDataRequestErrorLog", ex.Message]
            );
            throw new BudgetBoardServiceException(responseLocalizer["SimpleFinDataRequestError"]);
        }
    }

    private async Task<List<string>> RefreshSimpleFinAccountsAsync(
        ApplicationUser userData,
        IEnumerable<ISimpleFinAccountData> simpleFinAccounts
    )
    {
        List<string> errors = [];

        foreach (var simpleFinAccount in simpleFinAccounts)
        {
            try
            {
                var existingOrganization = userData.SimpleFinOrganizations.SingleOrDefault(o =>
                    o.Domain == simpleFinAccount.Org.Domain
                );
                if (existingOrganization == null)
                {
                    var simpleFinOrganization = simpleFinAccount.Org;
                    await simpleFinOrganizationService.CreateSimpleFinOrganizationAsync(
                        userData.Id,
                        new SimpleFinOrganizationCreateRequest
                        {
                            Domain = simpleFinOrganization.Domain,
                            SimpleFinUrl = simpleFinOrganization.SimpleFinUrl,
                            Name = simpleFinOrganization.Name,
                            Url = simpleFinOrganization.Url,
                            SyncID = simpleFinOrganization.SyncID,
                        }
                    );

                    existingOrganization = userData.SimpleFinOrganizations.SingleOrDefault(o =>
                        o.Domain == simpleFinAccount.Org.Domain
                    );
                    if (existingOrganization == null)
                    {
                        logger.LogError(
                            "{LogMessage}",
                            logLocalizer[
                                "SyncSimpleFinOrganizationCreationErrorLog",
                                simpleFinAccount.Name
                            ]
                        );
                        errors.Add(
                            responseLocalizer[
                                "SyncSimpleFinOrganizationCreationError",
                                simpleFinAccount.Name
                            ]
                        );
                        continue;
                    }
                }
                else
                {
                    await simpleFinOrganizationService.UpdateSimpleFinOrganizationAsync(
                        userData.Id,
                        new SimpleFinOrganizationUpdateRequest
                        {
                            ID = existingOrganization.ID,
                            Domain = simpleFinAccount.Org.Domain,
                            SimpleFinUrl = simpleFinAccount.Org.SimpleFinUrl,
                            Name = simpleFinAccount.Org.Name,
                            Url = simpleFinAccount.Org.Url,
                        }
                    );
                }

                var existingAccount = userData.SimpleFinAccounts.SingleOrDefault(a =>
                    a.SyncID == simpleFinAccount.Id
                    && a.Organization?.Domain == simpleFinAccount.Org.Domain
                );
                if (existingAccount == null)
                {
                    await simpleFinAccountService.CreateSimpleFinAccountAsync(
                        userData.Id,
                        new SimpleFinAccountCreateRequest
                        {
                            SyncID = simpleFinAccount.Id,
                            Name = simpleFinAccount.Name,
                            Currency = simpleFinAccount.Currency,
                            Balance = decimal.Parse(
                                simpleFinAccount.Balance,
                                CultureInfo.InvariantCulture.NumberFormat
                            ),
                            BalanceDate = simpleFinAccount.BalanceDate,
                            OrganizationId = existingOrganization.ID,
                        }
                    );
                }
                else
                {
                    await simpleFinAccountService.UpdateSimpleFinAccountAsync(
                        userData.Id,
                        new SimpleFinAccountUpdateRequest
                        {
                            ID = existingAccount.ID,
                            SyncID = simpleFinAccount.Id,
                            Name = simpleFinAccount.Name,
                            Currency = simpleFinAccount.Currency,
                            Balance = decimal.Parse(
                                simpleFinAccount.Balance,
                                CultureInfo.InvariantCulture.NumberFormat
                            ),
                            BalanceDate = DateTimeOffset
                                .FromUnixTimeSeconds(simpleFinAccount.BalanceDate)
                                .UtcDateTime,
                            LastSync = existingAccount.LastSync,
                        }
                    );
                }
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "{LogMessage}",
                    logLocalizer[
                        "SimpleFinAccountSyncExceptionLog",
                        simpleFinAccount.Name,
                        ex.Message
                    ]
                );
                errors.Add(
                    responseLocalizer["SimpleFinAccountSyncException", simpleFinAccount.Name]
                );
            }
        }

        return errors;
    }

    private async Task<List<string>> SyncAccountsAsync(
        ApplicationUser userData,
        IEnumerable<ISimpleFinAccountData> accountsData
    )
    {
        List<string> errors = [];
        foreach (var accountData in accountsData)
        {
            var simpleFinAccount = userData.SimpleFinAccounts.FirstOrDefault(a =>
                a.SyncID == accountData.Id
            );
            if (simpleFinAccount == null)
            {
                logger.LogError(
                    "{LogMessage}",
                    logLocalizer["SimpleFinAccountNotFoundForSyncLog", accountData.Name]
                );
                errors.Add(
                    responseLocalizer["SimpleFinAccountNotFoundForSyncError", accountData.Name]
                );

                continue;
            }

            var linkedAccount = userData.Accounts.FirstOrDefault(a =>
                a.ID == simpleFinAccount.LinkedAccountId
            );
            if (linkedAccount == null)
            {
                logger.LogInformation(
                    "{LogMessage}",
                    logLocalizer["SimpleFinAccountNotLinkedLog", accountData.Name]
                );
                continue;
            }

            // Deleted accounts do not get updated during sync.
            if (linkedAccount.Deleted.HasValue)
            {
                logger.LogInformation(
                    "{LogMessage}",
                    logLocalizer["SimpleFinAccountDeletedSkipLog", linkedAccount.Name]
                );
                continue;
            }

            try
            {
                var transactionErrors = await SyncTransactionsAsync(
                    userData,
                    simpleFinAccount,
                    accountData.Transactions
                );
                errors.AddRange(transactionErrors);

                var balanceSyncErrors = await SyncBalancesAsync(
                    userData,
                    simpleFinAccount.ID,
                    accountData
                );
                errors.AddRange(balanceSyncErrors);

                if (transactionErrors.Count == 0 && balanceSyncErrors.Count == 0)
                {
                    simpleFinAccount.LastSync = nowProvider.UtcNow;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "{LogMessage}",
                    logLocalizer["SimpleFinAccountSyncExceptionLog", accountData.Name, ex.Message]
                );
                errors.Add(responseLocalizer["SimpleFinAccountSyncException", accountData.Name]);
            }
        }

        return errors;
    }

    private async Task<List<string>> SyncTransactionsAsync(
        ApplicationUser userData,
        SimpleFinAccount simpleFinAccount,
        IEnumerable<ISimpleFinTransactionData> transactionsData
    )
    {
        List<string> errors = [];
        if (!transactionsData.Any())
            return errors;

        var userAccount = userData.Accounts.FirstOrDefault(a =>
            a.SimpleFinAccount != null && a.SimpleFinAccount.ID == simpleFinAccount.ID
        );
        if (userAccount == null)
        {
            logger.LogError(
                "{LogMessage}",
                logLocalizer["SimpleFinAccountNotFoundForTransactionLog", simpleFinAccount.ID]
            );
            errors.Add(
                responseLocalizer[
                    "SimpleFinAccountNotFoundForTransactionError",
                    simpleFinAccount.ID
                ]
            );
            return errors;
        }

        List<Transaction> userTransactions =
        [
            .. userAccount.Transactions.OrderByDescending(t => t.Date),
        ];

        // SyncStartDate allows the user to specify a date from which to start syncing transactions.
        // If it is unset, all transactions will be synced.
        var transactionsToSync = transactionsData.Where(t =>
            !simpleFinAccount.SyncStartDate.HasValue
            || DateOnly.FromDateTime(
                DateTime.UnixEpoch.AddSeconds(t.Pending ? t.TransactedAt : t.Posted)
            ) >= simpleFinAccount.SyncStartDate.Value
        );

        foreach (var transactionData in transactionsToSync)
        {
            if (
                userTransactions.Any(t =>
                    (t.SyncID ?? string.Empty).Equals(
                        transactionData.Id,
                        StringComparison.InvariantCulture
                    )
                )
            )
            {
                // Transaction already exists.
                continue;
            }

            var newTransaction = new TransactionCreateRequest
            {
                SyncID = transactionData.Id,
                Amount = decimal.Parse(transactionData.Amount),
                Date = DateOnly.FromDateTime(
                    transactionData.Pending
                        ? DateTime.UnixEpoch.AddSeconds(transactionData.TransactedAt)
                        : DateTime.UnixEpoch.AddSeconds(transactionData.Posted)
                ),
                MerchantName = transactionData.Description,
                Source = EnumText<TransactionSource>.From(TransactionSource.SimpleFIN),
                AccountID = userAccount.ID,
            };

            await transactionService.CreateTransactionAsync(userData, newTransaction);
        }

        return errors;
    }

    private async Task<List<string>> SyncBalancesAsync(
        ApplicationUser userData,
        Guid simpleFinAccountId,
        ISimpleFinAccountData accountData
    )
    {
        List<string> errors = [];
        var error = await SyncHelpers.SyncBalance(
            userData,
            new BalanceCreateRequest
            {
                AccountID = userData
                    .Accounts.First(a =>
                        a.SimpleFinAccount != null && a.SimpleFinAccount.ID == simpleFinAccountId
                    )
                    .ID,
                Amount = decimal.Parse(
                    accountData.Balance,
                    CultureInfo.InvariantCulture.NumberFormat
                ),
                Date = DateOnly.FromDateTime(
                    DateTime.UnixEpoch.AddSeconds(accountData.BalanceDate)
                ),
            },
            balanceService
        );
        if (error.HasValue)
        {
            errors.Add(responseLocalizer[error.Value.ErrorKey, [.. error.Value.ErrorParams]]);
        }

        return errors;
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
