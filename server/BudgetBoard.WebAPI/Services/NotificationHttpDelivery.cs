using System.Diagnostics;
using System.Text.Json;
using BudgetBoard.WebAPI.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Services;

internal static class NotificationHttpDelivery
{
    public static async Task<bool> SendAsync(
        IHttpClientFactory httpClientFactory,
        string clientName,
        string destinationName,
        Action<HttpRequestMessage> configureRequest,
        ILogger logger,
        IStringLocalizer<ApiLogStrings> logLocalizer,
        CancellationToken cancellationToken
    )
    {
        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            using var request = new HttpRequestMessage();
            configureRequest(request);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var response = await httpClientFactory
                .CreateClient(clientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "{LogMessage}",
                    logLocalizer[
                        "NotificationDestinationHttpFailureWithElapsedLog",
                        destinationName,
                        (int)response.StatusCode,
                        (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds
                    ]
                );
                return false;
            }

            return true;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer[
                    "NotificationDestinationSendFailedWithElapsedLog",
                    destinationName,
                    exception.GetType().Name,
                    GetFailureCategory(exception),
                    (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds
                ]
            );
            return false;
        }
    }

    private static SendFailureCategory GetFailureCategory(Exception exception) =>
        exception switch
        {
            OperationCanceledException => SendFailureCategory.TimeoutOrCancellation,
            HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } =>
                SendFailureCategory.NameResolution,
            HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } =>
                SendFailureCategory.SecureConnection,
            HttpRequestException => SendFailureCategory.Network,
            JsonException or InvalidOperationException => SendFailureCategory.Configuration,
            _ => SendFailureCategory.Unexpected,
        };

    private enum SendFailureCategory
    {
        TimeoutOrCancellation,
        NameResolution,
        SecureConnection,
        Network,
        Configuration,
        Unexpected,
    }
}
