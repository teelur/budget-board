using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Services;

public sealed class NotificationNtfySender(
    IHttpClientFactory httpClientFactory,
    ILogger<NotificationNtfySender> logger,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IStringLocalizer<ApiResponseStrings> responseLocalizer,
    IStringLocalizer<ResponseStrings> messageLocalizer
) : INotificationDestinationProvider
{
    public const string ClientName = "NotificationNtfy";
    private const int MaxMessageLength = 4000;

    public NotificationDestinationProvider Provider => NotificationDestinationProvider.Ntfy;

    public string BuildConfiguration(
        NotificationDestinationRequest request,
        string? existingConfiguration
    )
    {
        var previous = existingConfiguration is null
            ? null
            : JsonSerializer.Deserialize<NtfyConfiguration>(existingConfiguration)
                ?? throw new InvalidOperationException(
                    responseLocalizer["NotificationInvalidConfiguration"].Value
                );
        var serverUrl = request.NtfyServerUrl ?? previous?.ServerUrl ?? "https://ntfy.sh";
        var topic = request.NtfyTopic ?? previous?.Topic;
        var accessToken =
            request.NtfyAccessToken is null ? previous?.AccessToken
            : request.NtfyAccessToken == NotificationSecretMask.Masked ? previous?.AccessToken
            : string.IsNullOrWhiteSpace(request.NtfyAccessToken) ? null
            : request.NtfyAccessToken.Trim();

        if (
            !NotificationWebhookSender.IsValidUrl(serverUrl)
            || !Uri.TryCreate(serverUrl, UriKind.Absolute, out var serverUri)
            || !string.IsNullOrEmpty(serverUri.Query)
        )
        {
            throw new ArgumentException(
                responseLocalizer["NotificationNtfyServerUrlInvalid"].Value
            );
        }
        if (
            string.IsNullOrWhiteSpace(topic)
            || topic.Length > 128
            || topic.Any(character =>
                char.IsWhiteSpace(character)
                || char.IsControl(character)
                || character is '/' or '?' or '#'
            )
        )
        {
            throw new ArgumentException(responseLocalizer["NotificationNtfyTopicInvalid"].Value);
        }
        if (accessToken is { Length: > 2048 } || accessToken?.Any(char.IsControl) is true)
        {
            throw new ArgumentException(
                responseLocalizer["NotificationNtfyAccessTokenInvalid"].Value
            );
        }

        return JsonSerializer.Serialize(
            new NtfyConfiguration(serverUri.AbsoluteUri.TrimEnd('/'), topic, accessToken)
        );
    }

    public NotificationProviderConfigurationDetails ReadConfiguration(string configuration)
    {
        var ntfyConfiguration =
            JsonSerializer.Deserialize<NtfyConfiguration>(configuration)
            ?? throw new InvalidOperationException(
                responseLocalizer["NotificationInvalidConfiguration"].Value
            );
        return new NotificationProviderConfigurationDetails(
            NtfyServerUrl: ntfyConfiguration.ServerUrl,
            NtfyTopic: ntfyConfiguration.Topic,
            NtfyAccessToken: ntfyConfiguration.AccessToken is null
                ? null
                : NotificationSecretMask.Masked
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
                    JsonSerializer.Deserialize<NtfyConfiguration>(destination.Configuration)
                    ?? throw new InvalidOperationException(
                        responseLocalizer["NotificationInvalidConfiguration"].Value
                    );
                var endpoint = new Uri(
                    $"{configuration.ServerUrl.TrimEnd('/')}/{Uri.EscapeDataString(configuration.Topic)}"
                );
                request.Method = HttpMethod.Post;
                request.RequestUri = endpoint;
                request.Content = new StringContent(
                    NotificationMessageFormatter.Truncate(
                        BuildMessage(
                            notification,
                            destination.IncludeFinancialDetails,
                            messageLocalizer
                        ),
                        MaxMessageLength
                    ),
                    Encoding.UTF8,
                    "text/plain"
                );
                request.Headers.TryAddWithoutValidation(
                    "Title",
                    NotificationMessageFormatter.GetTitle(messageLocalizer)
                );
                if (
                    destination.IncludeFinancialDetails
                    && notification.TransactionSummary is not null
                )
                {
                    request.Headers.TryAddWithoutValidation("Markdown", "yes");
                }
                if (!string.IsNullOrEmpty(configuration.AccessToken))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue(
                        "Bearer",
                        configuration.AccessToken
                    );
                }
            },
            logger,
            logLocalizer,
            cancellationToken
        );

    private static string BuildMessage(
        NotificationEvent notification,
        bool includeDetails,
        IStringLocalizer<ResponseStrings> localizer
    )
    {
        if (includeDetails && notification.TransactionSummary is { } summary)
        {
            var lines = summary.Items.Select(item =>
                $"- **{EscapeMarkdown(item.Merchant)}**{Environment.NewLine}"
                + $"  {EscapeMarkdown(item.DisplayDate)} · {EscapeMarkdown(item.Category)} — **{EscapeMarkdown(item.DisplayAmount)}**"
            );
            var transactionDetails = string.Join(Environment.NewLine, lines);
            if (summary.OmittedCount > 0)
            {
                transactionDetails +=
                    $"{Environment.NewLine}{Environment.NewLine}{localizer["NotificationMoreTransactions", summary.OmittedCount].Value}";
            }

            return $"{notification.Message}{Environment.NewLine}{Environment.NewLine}{transactionDetails}";
        }

        var details = NotificationMessageFormatter.GetFinancialDetails(
            notification,
            includeDetails,
            MaxMessageLength
        );
        return details is null
            ? notification.Message
            : $"{notification.Message}{Environment.NewLine}{Environment.NewLine}{details}";
    }

    private static string EscapeMarkdown(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("*", "\\*", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal)
            .Replace("`", "\\`", StringComparison.Ordinal)
            .Replace("[", "\\[", StringComparison.Ordinal)
            .Replace("]", "\\]", StringComparison.Ordinal);
}
