using System.Net;
using System.Text.Json;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

public class NotificationNativeProviderTests
{
    [Fact]
    public async Task NtfySender_PostsToConfiguredServerWithBearerToken()
    {
        var handler = new CapturingHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory
            .Setup(clientFactory => clientFactory.CreateClient(NotificationNtfySender.ClientName))
            .Returns(new HttpClient(handler));
        var sender = new NotificationNtfySender(
            factory.Object,
            Mock.Of<ILogger<NotificationNtfySender>>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>(),
            CreateMessageLocalizer()
        );
        var configuration = sender.BuildConfiguration(
            new NotificationDestinationRequest
            {
                Name = "ntfy",
                Provider = EnumText<NotificationDestinationProvider>.From(
                    NotificationDestinationProvider.Ntfy
                ),
                NtfyServerUrl = "https://ntfy.example/",
                NtfyTopic = "budget-board",
                NtfyAccessToken = "secret",
                EventTypes = [],
            },
            null
        );

        var sent = await sender.SendAsync(
            CreateDestination(NotificationDestinationProvider.Ntfy, configuration),
            new NotificationEvent(Guid.NewGuid(), "sync_failed", "Sync failed"),
            CancellationToken.None
        );

        sent.Should().BeTrue();
        handler.Method.Should().Be(HttpMethod.Post);
        handler.RequestUri.Should().Be(new Uri("https://ntfy.example/budget-board"));
        handler.Authorization.Should().Be("Bearer secret");
        handler.Title.Should().Be("Budget Board");
        handler.ContentType.Should().Be("text/plain; charset=utf-8");
        handler.Body.Should().Be("Sync failed");
    }

    [Fact]
    public async Task DiscordSender_SendsEmbedAndDisablesAllowedMentions()
    {
        var handler = new CapturingHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory
            .Setup(clientFactory =>
                clientFactory.CreateClient(NotificationDiscordSender.ClientName)
            )
            .Returns(new HttpClient(handler));
        var sender = new NotificationDiscordSender(
            factory.Object,
            Mock.Of<ILogger<NotificationDiscordSender>>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>(),
            CreateMessageLocalizer()
        );
        var configuration = sender.BuildConfiguration(
            new NotificationDestinationRequest
            {
                Name = "discord",
                Provider = EnumText<NotificationDestinationProvider>.From(
                    NotificationDestinationProvider.Discord
                ),
                DiscordWebhookUrl = "https://discord.com/api/webhooks/123456789012345678/secret",
                EventTypes = [],
            },
            null
        );

        var sent = await sender.SendAsync(
            CreateDestination(NotificationDestinationProvider.Discord, configuration),
            new NotificationEvent(Guid.NewGuid(), "sync_failed", "Sync failed"),
            CancellationToken.None
        );

        sent.Should().BeTrue();
        handler.Method.Should().Be(HttpMethod.Post);
        handler.RequestUri!.Host.Should().Be("discord.com");
        handler.RequestUri.Query.Should().Be("?wait=true");
        using var payload = JsonDocument.Parse(handler.Body!);
        payload
            .RootElement.GetProperty("embeds")[0]
            .GetProperty("title")
            .GetString()
            .Should()
            .Be("Budget Board");
        payload
            .RootElement.GetProperty("embeds")[0]
            .GetProperty("description")
            .GetString()
            .Should()
            .Be("Sync failed");
        payload
            .RootElement.GetProperty("allowed_mentions")
            .GetProperty("parse")
            .GetArrayLength()
            .Should()
            .Be(0);
    }

    [Fact]
    public async Task NtfySender_FormatsTransactionDetailsAsMarkdown()
    {
        var handler = new CapturingHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory
            .Setup(clientFactory => clientFactory.CreateClient(NotificationNtfySender.ClientName))
            .Returns(new HttpClient(handler));
        var sender = new NotificationNtfySender(
            factory.Object,
            Mock.Of<ILogger<NotificationNtfySender>>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>(),
            CreateMessageLocalizer()
        );
        var configuration = sender.BuildConfiguration(
            new NotificationDestinationRequest
            {
                Name = "ntfy",
                Provider = EnumText<NotificationDestinationProvider>.From(
                    NotificationDestinationProvider.Ntfy
                ),
                NtfyTopic = "budget-board",
                EventTypes = [],
            },
            null
        );
        var destination = CreateDestination(NotificationDestinationProvider.Ntfy, configuration);
        destination.IncludeFinancialDetails = true;

        await sender.SendAsync(
            destination,
            CreateTransactionNotification(),
            CancellationToken.None
        );

        handler.Markdown.Should().Be("yes");
        handler
            .Body.Should()
            .Contain("- **Market**")
            .And.Contain("12/22/2026 · Food: Groceries — **-$42.50**");
    }

    [Fact]
    public async Task DiscordSender_FormatsEachTransactionAsAnEmbedField()
    {
        var handler = new CapturingHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory
            .Setup(clientFactory =>
                clientFactory.CreateClient(NotificationDiscordSender.ClientName)
            )
            .Returns(new HttpClient(handler));
        var sender = new NotificationDiscordSender(
            factory.Object,
            Mock.Of<ILogger<NotificationDiscordSender>>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>(),
            CreateMessageLocalizer()
        );
        var configuration = sender.BuildConfiguration(
            new NotificationDestinationRequest
            {
                Name = "discord",
                Provider = EnumText<NotificationDestinationProvider>.From(
                    NotificationDestinationProvider.Discord
                ),
                DiscordWebhookUrl = "https://discord.com/api/webhooks/123456789012345678/secret",
                EventTypes = [],
            },
            null
        );
        var destination = CreateDestination(NotificationDestinationProvider.Discord, configuration);
        destination.IncludeFinancialDetails = true;

        await sender.SendAsync(
            destination,
            CreateTransactionNotification(),
            CancellationToken.None
        );

        using var payload = JsonDocument.Parse(handler.Body!);
        var fields = payload.RootElement.GetProperty("embeds")[0].GetProperty("fields");
        fields.GetArrayLength().Should().Be(2);
        fields[0].GetProperty("name").GetString().Should().Be("Market");
        fields[0]
            .GetProperty("value")
            .GetString()
            .Should()
            .Be($"12/22/2026 · Food: Groceries{Environment.NewLine}-$42.50");
        fields[1].GetProperty("value").GetString().Should().Be("NotificationMoreTransactions [2]");
    }

    [Fact]
    public async Task DiscordSender_LimitsTransactionEmbedToDiscordCharacterBudget()
    {
        var handler = new CapturingHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory
            .Setup(clientFactory =>
                clientFactory.CreateClient(NotificationDiscordSender.ClientName)
            )
            .Returns(new HttpClient(handler));
        var sender = new NotificationDiscordSender(
            factory.Object,
            Mock.Of<ILogger<NotificationDiscordSender>>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>(),
            CreateMessageLocalizer()
        );
        var configuration = sender.BuildConfiguration(
            new NotificationDestinationRequest
            {
                Name = "discord",
                Provider = EnumText<NotificationDestinationProvider>.From(
                    NotificationDestinationProvider.Discord
                ),
                DiscordWebhookUrl = "https://discord.com/api/webhooks/123456789012345678/secret",
                EventTypes = [],
            },
            null
        );
        var destination = CreateDestination(NotificationDestinationProvider.Discord, configuration);
        destination.IncludeFinancialDetails = true;
        var items = Enumerable
            .Range(0, 10)
            .Select(_ => new NotificationTransactionItem(
                new DateOnly(2026, 12, 22),
                new string('M', 500),
                new string('C', 1500),
                -42.5m,
                "12/22/2026",
                new string('A', 1200)
            ))
            .ToList();
        var notification = new NotificationEvent(
            Guid.NewGuid(),
            NotificationEventTypes.TransactionsAdded,
            new string('D', 4000),
            "transaction details",
            new NotificationTransactionSummary("USD", 2, items, 0)
        );

        await sender.SendAsync(destination, notification, CancellationToken.None);

        using var payload = JsonDocument.Parse(handler.Body!);
        var embed = payload.RootElement.GetProperty("embeds")[0];
        var fields = embed.GetProperty("fields");
        var characterCount =
            embed.GetProperty("title").GetString()!.Length
            + embed.GetProperty("description").GetString()!.Length
            + fields
                .EnumerateArray()
                .Sum(field =>
                    field.GetProperty("name").GetString()!.Length
                    + field.GetProperty("value").GetString()!.Length
                );
        characterCount.Should().BeLessThanOrEqualTo(6000);
        fields.GetArrayLength().Should().BeLessThan(items.Count);
        fields[1].GetProperty("value").GetString().Should().Be("NotificationMoreTransactions [9]");
    }

    [Theory]
    [InlineData("https://discord.com.example/api/webhooks/123456789012345678/secret")]
    [InlineData("http://discord.com/api/webhooks/123456789012345678/secret")]
    public void DiscordSender_RejectsInvalidOrInsecureWebhookUrls(string webhookUrl)
    {
        var sender = new NotificationDiscordSender(
            Mock.Of<IHttpClientFactory>(),
            Mock.Of<ILogger<NotificationDiscordSender>>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>(),
            TestHelper.CreateMockLocalizer<ResponseStrings>()
        );

        var action = () =>
            sender.BuildConfiguration(
                new NotificationDestinationRequest
                {
                    Name = "discord",
                    Provider = EnumText<NotificationDestinationProvider>.From(
                        NotificationDestinationProvider.Discord
                    ),
                    DiscordWebhookUrl = webhookUrl,
                    EventTypes = [],
                },
                null
            );

        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task DiscordSender_DoesNotSendStoredHttpWebhookUrl()
    {
        var handler = new CapturingHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory
            .Setup(clientFactory =>
                clientFactory.CreateClient(NotificationDiscordSender.ClientName)
            )
            .Returns(new HttpClient(handler));
        var sender = new NotificationDiscordSender(
            factory.Object,
            Mock.Of<ILogger<NotificationDiscordSender>>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>(),
            CreateMessageLocalizer()
        );
        var configuration = JsonSerializer.Serialize(
            new { WebhookUrl = "http://discord.com/api/webhooks/123456789012345678/secret" }
        );

        var sent = await sender.SendAsync(
            CreateDestination(NotificationDestinationProvider.Discord, configuration),
            new NotificationEvent(Guid.NewGuid(), "sync_failed", "Sync failed"),
            CancellationToken.None
        );

        sent.Should().BeFalse();
        handler.RequestUri.Should().BeNull();
    }

    [Theory]
    [InlineData(NotificationDestinationProvider.Webhook, false)]
    [InlineData(NotificationDestinationProvider.Ntfy, false)]
    [InlineData(NotificationDestinationProvider.Discord, false)]
    [InlineData(NotificationDestinationProvider.Webhook, true)]
    [InlineData(NotificationDestinationProvider.Ntfy, true)]
    [InlineData(NotificationDestinationProvider.Discord, true)]
    public async Task SendAsync_LogsSafeFailureAndReturnsFalse(
        NotificationDestinationProvider provider,
        bool throws
    )
    {
        var factory = new Mock<IHttpClientFactory>();
        var handler = new FailureHandler(throws);
        factory
            .Setup(item => item.CreateClient(It.IsAny<string>()))
            .Returns(new HttpClient(handler));
        var logs = new List<(LogLevel Level, string Message)>();
        var logLocalizer = TestHelper.CreateMockLocalizer<ApiLogStrings>();
        var responseLocalizer = TestHelper.CreateMockLocalizer<ApiResponseStrings>();
        INotificationDestinationProvider sender = provider switch
        {
            NotificationDestinationProvider.Webhook => new NotificationWebhookSender(
                factory.Object,
                new RecordingLogger<NotificationWebhookSender>(logs),
                logLocalizer,
                responseLocalizer
            ),
            NotificationDestinationProvider.Ntfy => new NotificationNtfySender(
                factory.Object,
                new RecordingLogger<NotificationNtfySender>(logs),
                logLocalizer,
                responseLocalizer,
                CreateMessageLocalizer()
            ),
            NotificationDestinationProvider.Discord => new NotificationDiscordSender(
                factory.Object,
                new RecordingLogger<NotificationDiscordSender>(logs),
                logLocalizer,
                responseLocalizer,
                CreateMessageLocalizer()
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(provider)),
        };
        var request = new NotificationDestinationRequest
        {
            Name = "target",
            Provider = EnumText<NotificationDestinationProvider>.From(provider),
            Url = "https://example.test/secret",
            NtfyServerUrl = "https://example.test",
            NtfyTopic = "topic",
            NtfyAccessToken = "secret",
            DiscordWebhookUrl = "https://discord.com/api/webhooks/123456789012345678/secret",
            EventTypes = [],
        };
        var destination = CreateDestination(provider, sender.BuildConfiguration(request, null));
        destination.Name = "target";

        var sent = await sender.SendAsync(
            destination,
            new NotificationEvent(Guid.NewGuid(), "sync_failed", "message"),
            CancellationToken.None
        );

        sent.Should().BeFalse();
        handler.Attempts.Should().Be(1);
        var log = logs.Should().ContainSingle().Which;
        log.Level.Should().Be(LogLevel.Warning);
        var message = log.Message;
        message.Should().Contain("target").And.NotContain("secret").And.NotContain("example.test");
        if (throws)
        {
            message.Should().Contain("HttpRequestException").And.Contain("Network");
            message.Should().MatchRegex(@"\[target, HttpRequestException, Network, \d+\]");
        }
        else
        {
            message.Should().MatchRegex(@"\[target, 500, \d+\]");
        }
    }

    private static NotificationDestination CreateDestination(
        NotificationDestinationProvider provider,
        string configuration
    ) =>
        new()
        {
            ID = Guid.NewGuid(),
            UserID = Guid.NewGuid(),
            Name = EnumText<NotificationDestinationProvider>.From(provider),
            Provider = provider,
            Configuration = configuration,
            EventTypes = "[]",
        };

    private static IStringLocalizer<ResponseStrings> CreateMessageLocalizer()
    {
        var localizer = new Mock<IStringLocalizer<ResponseStrings>>();
        localizer
            .Setup(item => item[It.IsAny<string>()])
            .Returns((string key) => new LocalizedString(key, key));
        localizer
            .Setup(item => item[It.IsAny<string>(), It.IsAny<object[]>()])
            .Returns(
                (string key, object[] arguments) =>
                    new LocalizedString(key, $"{key} [{string.Join(", ", arguments)}]")
            );
        localizer
            .Setup(item => item["NotificationTitle"])
            .Returns(new LocalizedString("NotificationTitle", "Budget Board"));
        return localizer.Object;
    }

    private static NotificationEvent CreateTransactionNotification()
    {
        var summary = new NotificationTransactionSummary(
            "USD",
            2,
            [
                new NotificationTransactionItem(
                    new DateOnly(2026, 12, 22),
                    "Market",
                    "Food: Groceries",
                    -42.5m,
                    "12/22/2026",
                    "-$42.50"
                ),
            ],
            2
        );
        return new NotificationEvent(
            Guid.NewGuid(),
            NotificationEventTypes.TransactionsAdded,
            "1 new transaction was added.",
            "12/22/2026 — Market — Food: Groceries — -$42.50",
            summary
        );
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? Authorization { get; private set; }
        public string? Title { get; private set; }
        public string? Markdown { get; private set; }
        public string? ContentType { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Method = request.Method;
            RequestUri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            Title = request.Headers.TryGetValues("Title", out var titleValues)
                ? string.Join(", ", titleValues)
                : null;
            Markdown = request.Headers.TryGetValues("Markdown", out var markdownValues)
                ? string.Join(", ", markdownValues)
                : null;
            ContentType = request.Content?.Headers.ContentType?.ToString();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class FailureHandler(bool throws) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Attempts++;
            return throws
                ? Task.FromException<HttpResponseMessage>(
                    new HttpRequestException("https://example.test/secret")
                )
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        }
    }

    private sealed class RecordingLogger<T>(List<(LogLevel Level, string Message)> logs)
        : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => logs.Add((logLevel, formatter(state, exception)));
    }
}
