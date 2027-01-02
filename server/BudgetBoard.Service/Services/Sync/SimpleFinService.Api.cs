using System.Diagnostics;
using System.Text;
using System.Text.Json;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public partial class SimpleFinService
{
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
}
