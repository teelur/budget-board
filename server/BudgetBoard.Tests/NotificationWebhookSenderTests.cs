using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BudgetBoard.IntegrationTests;

public class NotificationWebhookSenderTests
{
    [Theory]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://localhost/")]
    [InlineData("http://service.localhost/")]
    [InlineData("http://0.1.2.3/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[::]/")]
    [InlineData("http://169.254.10.20/")]
    [InlineData("http://[fe80::1]/")]
    [InlineData("http://224.0.0.1/")]
    [InlineData("http://[ff02::1]/")]
    [InlineData("http://255.255.255.255/")]
    [InlineData("http://240.0.0.1/")]
    [InlineData("http://[fd00:ec2::254]/")]
    [InlineData("http://100.100.100.200/")]
    [InlineData("http://metadata.google.internal/")]
    public void IsValidUrl_RejectsLocalAndNonUnicastDestinations(string url)
    {
        NotificationWebhookSender.IsValidUrl(url).Should().BeFalse();
    }

    [Theory]
    [InlineData("http://10.0.0.5/")]
    [InlineData("http://172.18.0.5/")]
    [InlineData("http://192.168.1.5/")]
    [InlineData("http://[fd12::5]/")]
    public void IsValidUrl_AllowsPrivateLanDestinations(string url)
    {
        NotificationWebhookSender.IsValidUrl(url).Should().BeTrue();
    }

    [Fact]
    public async Task NotificationHttpHandler_RejectsHostnameResolvingToLoopback()
    {
        using var client = new HttpClient(
            NotificationWebhookSender.CreateNotificationHttpMessageHandler(
                TestHelper.CreateMockLocalizer<ResponseStrings>(),
                OutboundTargetAllowlist.Empty
            )
        );

        var action = () => client.GetAsync("http://localhost/");

        await action.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task NotificationHttpHandler_WhenSanityBlockedHostnameIsAllowlisted_ShouldNotConnect()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var client = new HttpClient(
                NotificationWebhookSender.CreateNotificationHttpMessageHandler(
                    TestHelper.CreateMockLocalizer<ResponseStrings>(),
                    OutboundTargetAllowlist.Parse("localhost", TestHelper.CreateMockLocalizer<ResponseStrings>())
                )
            )
            {
                Timeout = TimeSpan.FromSeconds(10),
            };

            var act = () => client.GetAsync($"http://localhost:{port}/");

            await act.Should().ThrowAsync<HttpRequestException>();
            listener.Pending().Should().BeFalse();
        }
        finally
        {
            listener.Stop();
        }
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "private details")]
    public async Task SendAsync_EscapesJsonAndRespectsFinancialDetailsOptIn(
        bool includeDetails,
        string expectedDetails
    )
    {
        var handler = new CapturingHandler(HttpStatusCode.NoContent);
        var sender = CreateSender(handler);
        var userId = Guid.NewGuid();
        var destination = CreateDestination(userId, includeDetails);

        var result = await sender.SendAsync(
            destination,
            new NotificationEvent(userId, "transaction_created", "A \"quoted\" event", "private details"),
            CancellationToken.None
        );

        result.Should().BeTrue();
        using var payload = JsonDocument.Parse(handler.Body!);
        payload.RootElement.GetProperty("message").GetString().Should().Be("A \"quoted\" event");
        payload.RootElement.GetProperty("details").GetString().Should().Be(expectedDetails);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task SendAsync_RendersTransactionDetailsAsAJsonArray(
        bool includeDetails,
        int expectedCount
    )
    {
        var handler = new CapturingHandler(HttpStatusCode.NoContent);
        var sender = CreateSender(handler);
        var userId = Guid.NewGuid();
        var destination = CreateDestination(
            userId,
            includeDetails,
            "{\"transactions\":{{transaction_details}}}"
        );
        var summary = new NotificationTransactionSummary(
            "USD",
            2,
            [
                new NotificationTransactionItem(
                    new DateOnly(2026, 12, 22),
                    "Market \"A\"",
                    "Food: Groceries",
                    -42.5m,
                    "12/22/2026",
                    "-$42.50"
                ),
            ],
            0
        );

        await sender.SendAsync(
            destination,
            new NotificationEvent(
                userId,
                NotificationEventTypes.TransactionsAdded,
                "1 new transaction was added.",
                "private details",
                summary
            ),
            CancellationToken.None
        );

        using var payload = JsonDocument.Parse(handler.Body!);
        var transactions = payload.RootElement.GetProperty("transactions");
        transactions.GetArrayLength().Should().Be(expectedCount);
        if (includeDetails)
        {
            transactions[0].GetProperty("merchant").GetString().Should().Be("Market \"A\"");
            transactions[0].GetProperty("amount").GetDecimal().Should().Be(-42.5m);
        }
    }

    [Theory]
    [InlineData(false, "Account sync completed with errors.")]
    [InlineData(true, "Account sync completed with errors.\n\nSimpleFIN: Invalid access token.")]
    public async Task SendAsync_DefaultStyleSyncMessageIncludesErrorsOnlyWhenOptedIn(
        bool includeDetails,
        string expectedMessage
    )
    {
        var handler = new CapturingHandler(HttpStatusCode.NoContent);
        var sender = CreateSender(handler);
        var userId = Guid.NewGuid();
        var destination = CreateDestination(
            userId,
            includeDetails,
            "{\"content\":\"{{message}}\"}"
        );

        var result = await sender.SendAsync(
            destination,
            new NotificationEvent(
                userId,
                NotificationEventTypes.SyncFailed,
                "Account sync completed with errors.",
                "SimpleFIN: Invalid access token."
            ),
            CancellationToken.None
        );

        result.Should().BeTrue();
        using var payload = JsonDocument.Parse(handler.Body!);
        payload.RootElement.GetProperty("content").GetString().Should().Be(expectedMessage);
    }

    [Theory]
    [InlineData(false, "Transaction import failed for 2 rows.")]
    [InlineData(true, "Transaction import failed for 2 rows.\n\nRow 2: Invalid account.")]
    public async Task SendAsync_DefaultStyleImportMessageIncludesErrorsOnlyWhenOptedIn(
        bool includeDetails,
        string expectedMessage
    )
    {
        var handler = new CapturingHandler(HttpStatusCode.NoContent);
        var sender = CreateSender(handler);
        var userId = Guid.NewGuid();
        var destination = CreateDestination(
            userId,
            includeDetails,
            "{\"content\":\"{{message}}\"}"
        );

        var result = await sender.SendAsync(
            destination,
            new NotificationEvent(
                userId,
                NotificationEventTypes.ImportFailed,
                "Transaction import failed for 2 rows.",
                "Row 2: Invalid account."
            ),
            CancellationToken.None
        );

        result.Should().BeTrue();
        using var payload = JsonDocument.Parse(handler.Body!);
        payload.RootElement.GetProperty("content").GetString().Should().Be(expectedMessage);
    }

    [Fact]
    public async Task SendAsync_FailureReturnsFalse()
    {
        var handler = new CapturingHandler(HttpStatusCode.BadRequest);
        var sender = CreateSender(handler);
        var userId = Guid.NewGuid();

        var result = await sender.SendAsync(
            CreateDestination(userId, false),
            new NotificationEvent(userId, "test", "test"),
            CancellationToken.None
        );

        result.Should().BeFalse();
    }

    [Fact]
    public async Task SendAsync_TimesOutWithoutRetry()
    {
        var handler = new HangingHandler();
        var logger = new CapturingLogger<NotificationWebhookSender>();
        var sender = CreateSender(handler, logger);
        var userId = Guid.NewGuid();
        var elapsed = Stopwatch.StartNew();

        var result = await sender.SendAsync(
            CreateDestination(userId, false),
            new NotificationEvent(userId, "test", "test"),
            CancellationToken.None
        );

        result.Should().BeFalse();
        handler.Attempts.Should().Be(1);
        elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
        logger.Messages.Should().ContainSingle().Which.Should().Contain("TimeoutOrCancellation");
    }

    [Fact]
    public async Task SendAsync_NetworkFailureLogsSanitizedCategory()
    {
        const string sensitiveMessage = "https://example.test/?token=do-not-log";
        var logger = new CapturingLogger<NotificationWebhookSender>();
        var sender = CreateSender(new ThrowingHandler(new HttpRequestException(sensitiveMessage)), logger);
        var userId = Guid.NewGuid();

        var result = await sender.SendAsync(
            CreateDestination(userId, false),
            new NotificationEvent(userId, "test", "test"),
            CancellationToken.None
        );

        result.Should().BeFalse();
        logger.Messages.Should().ContainSingle();
        logger.Messages[0].Should().Contain("Network").And.NotContain(sensitiveMessage);
    }

    private static NotificationWebhookSender CreateSender(
        HttpMessageHandler handler,
        ILogger<NotificationWebhookSender>? logger = null
    )
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(NotificationWebhookSender.ClientName))
            .Returns(new HttpClient(handler));
        return new NotificationWebhookSender(
            factory.Object,
            logger ?? Mock.Of<ILogger<NotificationWebhookSender>>(),
            TestHelper.CreateMockLocalizer<ApiLogStrings>(),
            TestHelper.CreateMockLocalizer<ApiResponseStrings>()
        );
    }

    private static NotificationDestination CreateDestination(
        Guid userId,
        bool includeDetails,
        string bodyTemplate = "{\"message\":\"{{message}}\",\"details\":\"{{financial_details}}\"}"
    ) => new()
    {
        UserID = userId,
        Name = "test",
        EventTypes = "[]",
        IncludeFinancialDetails = includeDetails,
        Configuration = JsonSerializer.Serialize(new
        {
            Url = "https://example.test/secret",
            Headers = new Dictionary<string, string>(),
            ContentType = "application/json",
            BodyTemplate = bodyTemplate,
        }),
    };

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromException<HttpResponseMessage>(exception);
    }

    private sealed class CapturingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status);
        }

    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Attempts++;
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Messages.Add(formatter(state, exception));
    }
}
