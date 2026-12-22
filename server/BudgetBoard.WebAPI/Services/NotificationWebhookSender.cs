using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Services;

public sealed partial class NotificationWebhookSender(
    IHttpClientFactory httpClientFactory,
    ILogger<NotificationWebhookSender> logger,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IStringLocalizer<ApiResponseStrings> responseLocalizer
) : INotificationDestinationProvider
{
    public const string ClientName = "NotificationWebhook";

    public string Provider => NotificationDestinationProviders.Webhook;

    internal static SocketsHttpHandler CreateNotificationHttpMessageHandler(
        IStringLocalizer<ResponseStrings> serviceResponseLocalizer,
        OutboundTargetAllowlist allowlist
    ) =>
        new()
        {
            AllowAutoRedirect = false,
            // A proxy would resolve and connect to the destination outside our address checks.
            UseProxy = false,
            ConnectCallback = (context, cancellationToken) =>
                AddressFilteredConnector.ConnectAsync(
                    context,
                    (host, address) =>
                        allowlist.Allows(host, address)
                        || PublicNetworkHttpHandler.IsInternalAddress(address),
                    serviceResponseLocalizer,
                    cancellationToken
                ),
        };

    [GeneratedRegex(@"\{\{(event_type|message|financial_details|transaction_details)\}\}")]
    private static partial Regex PlaceholderRegex();

    private const string DefaultBodyTemplate =
        "{\"content\":\"{{message}}\",\"details\":\"{{financial_details}}\",\"transactions\":{{transaction_details}}}";

    public string BuildConfiguration(
        NotificationDestinationRequest request,
        string? existingConfiguration
    )
    {
        var previous = existingConfiguration is null
            ? null
            : JsonSerializer.Deserialize<WebhookConfiguration>(existingConfiguration)
                ?? throw new InvalidOperationException(
                    responseLocalizer["NotificationInvalidConfiguration"].Value
                );
        var url =
            request.Url == NotificationSecretMask.Masked
                ? previous?.Url
                : request.Url ?? previous?.Url;
        var headers = request.Headers is null
            ? previous?.Headers ?? new Dictionary<string, string>()
            : request.Headers.ToDictionary(
                header =>
                    header.Key,
                header =>
                    header.Value == NotificationSecretMask.Masked
                        ? previous?.Headers.GetValueOrDefault(header.Key)
                            ?? header.Value
                        : header.Value,
                StringComparer.Ordinal
            );
        var contentType = request.ContentType ?? previous?.ContentType ?? "application/json";
        var template = request.BodyTemplate ?? previous?.BodyTemplate ?? DefaultBodyTemplate;
        if (!IsValidUrl(url))
        {
            throw new ArgumentException(responseLocalizer["NotificationWebhookUrlInvalid"].Value);
        }
        if (contentType is not ("application/json" or "text/plain"))
        {
            throw new ArgumentException(
                responseLocalizer["NotificationWebhookContentTypeInvalid"].Value
            );
        }
        if (
            template.Length > 8192
            || headers.Count > 20
            || headers.Any(h =>
                h.Key.Length > 128
                || h.Value is null
                || h.Value.Length > 2048
                || h.Key.Contains('\r')
                || h.Key.Contains('\n')
                || h.Value.Contains('\r')
                || h.Value.Contains('\n')
                || h.Key.Equals("Host", StringComparison.OrdinalIgnoreCase)
                || h.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)
                || h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)
                || h.Key.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            throw new ArgumentException(
                responseLocalizer["NotificationWebhookTemplateOrHeadersInvalid"].Value
            );
        }
        using var validationRequest = new HttpRequestMessage();
        if (
            headers.Any(header =>
                !validationRequest.Headers.TryAddWithoutValidation(header.Key, header.Value)
            )
        )
        {
            throw new ArgumentException(
                responseLocalizer["NotificationWebhookHeadersInvalid"].Value
            );
        }

        var configuration = new WebhookConfiguration(url!, headers, contentType, template);
        if (contentType == "application/json")
        {
            try
            {
                var sample = new NotificationEvent(Guid.Empty, "test", "test", "test");
                using var _ = JsonDocument.Parse(
                    Render(configuration, sample, request.IncludeFinancialDetails)
                );
            }
            catch (JsonException exception)
            {
                throw new ArgumentException(
                    responseLocalizer["NotificationWebhookJsonTemplateInvalid"].Value,
                    exception
                );
            }
        }

        return JsonSerializer.Serialize(configuration);
    }

    public NotificationProviderConfigurationDetails ReadConfiguration(string configuration)
    {
        var webhookConfiguration =
            JsonSerializer.Deserialize<WebhookConfiguration>(configuration)
            ?? throw new InvalidOperationException(
                responseLocalizer["NotificationInvalidConfiguration"].Value
            );
        return new NotificationProviderConfigurationDetails(
            Url: NotificationSecretMask.Masked,
            Headers: webhookConfiguration.Headers.Keys.ToDictionary(
                key => key,
                _ => NotificationSecretMask.Masked,
                StringComparer.Ordinal
            ),
            ContentType: webhookConfiguration.ContentType,
            BodyTemplate: webhookConfiguration.BodyTemplate
        );
    }

    public Task<bool> SendAsync(
        NotificationDestination destination,
        NotificationEvent notification,
        CancellationToken cancellationToken
    ) =>
        NotificationHttpDelivery.SendAsync(
            httpClientFactory,
            ClientName,
            destination.Name,
            request =>
            {
                var configuration =
                    JsonSerializer.Deserialize<WebhookConfiguration>(destination.Configuration)
                    ?? throw new InvalidOperationException(
                        responseLocalizer["NotificationInvalidConfiguration"].Value
                    );
                if (!IsValidUrl(configuration.Url))
                {
                    throw new InvalidOperationException(
                        responseLocalizer["NotificationDestinationInvalid"].Value
                    );
                }

                var body = Render(configuration, notification, destination.IncludeFinancialDetails);
                if (configuration.ContentType == "application/json")
                {
                    using var _ = JsonDocument.Parse(body);
                }

                request.Method = HttpMethod.Post;
                request.RequestUri = new Uri(configuration.Url);
                request.Content = new StringContent(body, Encoding.UTF8, configuration.ContentType);
                foreach (var header in configuration.Headers)
                {
                    request.Headers.Add(header.Key, header.Value);
                }
            },
            logger,
            logLocalizer,
            cancellationToken
        );

    internal static bool IsValidUrl(string? value)
    {
        if (
            value is null
            || value.Length > 4096
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
        )
        {
            return false;
        }

        var host = uri.Host.Trim('[', ']');
        var normalizedHost = host.TrimEnd('.');
        // Localhost names target this app's host, while Google's metadata alias can expose instance credentials.
        if (
            normalizedHost.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || normalizedHost.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || normalizedHost.Equals("metadata.google.internal", StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        if (
            IPAddress.TryParse(host, out var address)
            && PublicNetworkHttpHandler.IsSanityBlocked(address)
        )
        {
            return false;
        }

        return uri.Scheme is "http" or "https"
            && string.IsNullOrEmpty(uri.UserInfo)
            && string.IsNullOrEmpty(uri.Fragment);
    }

    internal static string Render(
        WebhookConfiguration configuration,
        NotificationEvent notification,
        bool includeFinancialDetails
    )
    {
        var message = notification.Message;
        if (
            notification.Type
                is NotificationEventTypes.SyncFailed
                    or NotificationEventTypes.ImportFailed
            && includeFinancialDetails
            && !string.IsNullOrWhiteSpace(notification.FinancialDetails)
            && !configuration.BodyTemplate.Contains(
                "{{financial_details}}",
                StringComparison.Ordinal
            )
            && configuration.BodyTemplate.Contains("{{message}}", StringComparison.Ordinal)
        )
        {
            message =
                $"{message}{Environment.NewLine}{Environment.NewLine}{notification.FinancialDetails}";
        }

        string Encode(string value) =>
            configuration.ContentType == "application/json"
                ? JsonEncodedText.Encode(value).ToString()
                : value;
        var transactionDetails = notification.TransactionSummary?.Items ?? [];
        string RenderTransactionDetails() =>
            configuration.ContentType == "application/json"
                ? JsonSerializer.Serialize(transactionDetails, JsonSerializerOptions.Web)
                : string.Join(
                    Environment.NewLine,
                    transactionDetails.Select(item =>
                        $"- {item.DisplayDate} — {item.Merchant} — {item.Category} — {item.DisplayAmount}"
                    )
                );

        return PlaceholderRegex()
            .Replace(
                configuration.BodyTemplate,
                match =>
                    match.Groups[1].Value == "transaction_details"
                        ? includeFinancialDetails
                            ? RenderTransactionDetails()
                            : configuration.ContentType == "application/json" ? "[]" : ""
                        : Encode(
                            match.Groups[1].Value switch
                            {
                                "event_type" => notification.Type,
                                "message" => message,
                                "financial_details" when includeFinancialDetails =>
                                    notification.FinancialDetails ?? "",
                                _ => "",
                            }
                        )
            );
    }
}
