using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Services;

public sealed class NotificationDiscordSender(
    IHttpClientFactory httpClientFactory,
    ILogger<NotificationDiscordSender> logger,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IStringLocalizer<ApiResponseStrings> responseLocalizer,
    IStringLocalizer<ResponseStrings> messageLocalizer
) : INotificationDestinationProvider
{
    public const string ClientName = "NotificationDiscord";
    private const int MaxEmbedLength = 6000;
    private const int MaxDescriptionLength = 4000;
    private const int MaxDetailsLength = 1000;

    public NotificationDestinationProvider Provider => NotificationDestinationProvider.Discord;

    public string BuildConfiguration(
        NotificationDestinationRequest request,
        string? existingConfiguration
    )
    {
        var previous = existingConfiguration is null
            ? null
            : JsonSerializer.Deserialize<DiscordConfiguration>(existingConfiguration)
                ?? throw new InvalidOperationException(
                    responseLocalizer["NotificationInvalidConfiguration"].Value
                );
        var webhookUrl =
            request.DiscordWebhookUrl == NotificationSecretMask.Masked
                ? previous?.WebhookUrl
                : request.DiscordWebhookUrl ?? previous?.WebhookUrl;
        if (!IsValidWebhookUrl(webhookUrl))
        {
            throw new ArgumentException(
                responseLocalizer["NotificationDiscordWebhookUrlInvalid"].Value
            );
        }

        return JsonSerializer.Serialize(new DiscordConfiguration(webhookUrl!));
    }

    public NotificationProviderConfigurationDetails ReadConfiguration(string configuration)
    {
        var discordConfiguration =
            JsonSerializer.Deserialize<DiscordConfiguration>(configuration)
            ?? throw new InvalidOperationException(
                responseLocalizer["NotificationInvalidConfiguration"].Value
            );
        return new NotificationProviderConfigurationDetails(
            DiscordWebhookUrl: NotificationSecretMask.Masked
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
                    JsonSerializer.Deserialize<DiscordConfiguration>(destination.Configuration)
                    ?? throw new InvalidOperationException(
                        responseLocalizer["NotificationInvalidConfiguration"].Value
                    );
                if (!IsValidWebhookUrl(configuration.WebhookUrl))
                {
                    throw new InvalidOperationException(
                        responseLocalizer["NotificationDiscordWebhookUrlInvalid"].Value
                    );
                }

                var financialDetails = NotificationMessageFormatter.GetFinancialDetails(
                    notification,
                    destination.IncludeFinancialDetails,
                    MaxDetailsLength
                );
                var title = NotificationMessageFormatter.Truncate(
                    NotificationMessageFormatter.GetTitle(messageLocalizer),
                    256
                );
                var description = NotificationMessageFormatter.Truncate(
                    notification.Message,
                    MaxDescriptionLength
                );
                var payload = new DiscordWebhookPayload(
                    [
                        new DiscordEmbed(
                            title,
                            description,
                            BuildDetailFields(
                                notification,
                                financialDetails,
                                messageLocalizer,
                                MaxEmbedLength - title.Length - description.Length
                            )
                        ),
                    ],
                    new DiscordAllowedMentions([])
                );
                request.Method = HttpMethod.Post;
                request.RequestUri = new UriBuilder(configuration.WebhookUrl)
                {
                    Query = "wait=true",
                }.Uri;
                request.Content = new StringContent(
                    JsonSerializer.Serialize(payload),
                    Encoding.UTF8,
                    "application/json"
                );
            },
            logger,
            logLocalizer,
            cancellationToken
        );

    private static DiscordEmbedField[] BuildDetailFields(
        NotificationEvent notification,
        string? financialDetails,
        IStringLocalizer<ResponseStrings> localizer,
        int maxCharacters
    )
    {
        if (financialDetails is null)
        {
            return [];
        }

        if (notification.TransactionSummary is not { } summary)
        {
            const string fieldName = "Details";
            var maxValueLength = Math.Min(MaxDetailsLength, maxCharacters - fieldName.Length);
            return maxValueLength > 0
                ?
                [
                    new DiscordEmbedField(
                        fieldName,
                        NotificationMessageFormatter.Truncate(financialDetails, maxValueLength)
                    ),
                ]
                : [];
        }

        var fields = new List<DiscordEmbedField>();
        foreach (var item in summary.Items)
        {
            var field = new DiscordEmbedField(
                NotificationMessageFormatter.Truncate(item.Merchant, 256),
                NotificationMessageFormatter.Truncate(
                    $"{item.DisplayDate} · {item.Category}{Environment.NewLine}{item.DisplayAmount}",
                    1024
                )
            );
            var fieldLength = field.Name.Length + field.Value.Length;
            if (fieldLength > maxCharacters)
            {
                break;
            }

            fields.Add(field);
            maxCharacters -= fieldLength;
        }

        var omittedCount = summary.OmittedCount + summary.Items.Count - fields.Count;
        if (omittedCount > 0 && maxCharacters > 1)
        {
            const string fieldName = "…";
            fields.Add(
                new DiscordEmbedField(
                    fieldName,
                    NotificationMessageFormatter.Truncate(
                        localizer["NotificationMoreTransactions", omittedCount].Value,
                        Math.Min(1024, maxCharacters - fieldName.Length)
                    )
                )
            );
        }

        return [.. fields];
    }

    private static bool IsValidWebhookUrl(string? value)
    {
        if (
            !NotificationWebhookSender.IsValidUrl(value)
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(uri.Query)
            || !(
                uri.Host.Equals("discord.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.Equals("discordapp.com", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            return false;
        }

        var path = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return path.Length == 4
            && path[0].Equals("api", StringComparison.OrdinalIgnoreCase)
            && path[1].Equals("webhooks", StringComparison.OrdinalIgnoreCase)
            && ulong.TryParse(path[2], out _)
            && path[3].Length is > 0 and <= 256
            && !path[3].Contains('%');
    }

    private sealed record DiscordWebhookPayload(
        [property: JsonPropertyName("embeds")] DiscordEmbed[] Embeds,
        [property: JsonPropertyName("allowed_mentions")] DiscordAllowedMentions AllowedMentions
    );

    private sealed record DiscordEmbed(
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("description")] string Description,
        [property: JsonPropertyName("fields")] DiscordEmbedField[] Fields
    );

    private sealed record DiscordEmbedField(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("value")] string Value
    );

    private sealed record DiscordAllowedMentions(
        [property: JsonPropertyName("parse")] string[] Parse
    );
}
