using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Resources;
using FluentAssertions;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.IntegrationTests.Helpers;

[Collection("IntegrationTests")]
public class PublicNetworkHttpHandlerTests
{
    private static readonly IStringLocalizer<ResponseStrings> s_localizer =
        TestHelper.CreateMockLocalizer<ResponseStrings>();

    [Fact]
    public async Task RedirectHandler_WhenRedirectTargetIsHttps_ShouldFollowRedirect()
    {
        var inner = new RecordingHandler(request =>
            request.RequestUri!.AbsolutePath == "/start"
                ? CreateRedirect(HttpStatusCode.Found, "https://example.com/next")
                : new HttpResponseMessage(HttpStatusCode.OK)
        );
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });

        using var response = await invoker.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "https://example.com/start"),
            CancellationToken.None
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        inner.Requests.Should().HaveCount(2);
        inner.Requests[1].RequestUri.Should().Be(new Uri("https://example.com/next"));
    }

    [Fact]
    public async Task RedirectHandler_WhenInitialRequestIsHttp_ShouldNotSend()
    {
        var inner = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });

        var request = new HttpRequestMessage(HttpMethod.Get, "http://example.com/accounts");
        request.Headers.TryAddWithoutValidation("Authorization", "Basic dXNlcjpwYXNz");
        var act = () => invoker.SendAsync(request, CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>();
        inner.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task RedirectHandler_WhenRedirectTargetIsHttp_ShouldThrow()
    {
        var inner = new RecordingHandler(_ => CreateRedirect(HttpStatusCode.Found, "http://example.com/next"));
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });

        var act = () =>
            invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://example.com/start"), CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>();
        inner.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task RedirectHandler_WhenRedirectIsBlocked_ShouldDisposeRedirectResponse()
    {
        var body = new MemoryStream();
        var inner = new RecordingHandler(_ =>
        {
            var response = CreateRedirect(HttpStatusCode.Found, "http://example.com/next");
            response.Content = new StreamContent(body);
            return response;
        });
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });

        var act = () =>
            invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://example.com/start"), CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>();
        body.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task RedirectHandler_WhenRedirectsExceedLimit_ShouldReturnLastRedirectResponse()
    {
        var inner = new RecordingHandler(_ => CreateRedirect(HttpStatusCode.Found, "https://example.com/again"));
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });

        using var response = await invoker.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "https://example.com/start"),
            CancellationToken.None
        );

        response.StatusCode.Should().Be(HttpStatusCode.Found);
        inner.Requests.Should().HaveCount(6);
    }

    [Fact]
    public async Task RedirectHandler_WhenPostIsRedirectedWithFound_ShouldSendGetWithoutAuthorization()
    {
        var inner = new RecordingHandler(request =>
            request.RequestUri!.AbsolutePath == "/start"
                ? CreateRedirect(HttpStatusCode.Found, "https://example.com/next")
                : new HttpResponseMessage(HttpStatusCode.OK)
        );
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });
        var request = new HttpRequestMessage(HttpMethod.Post, "https://example.com/start")
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Basic", "dTpw") },
        };

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        inner.Requests[1].Method.Should().Be(HttpMethod.Get);
        inner.Requests[1].Headers.Authorization.Should().BeNull();
    }

    [Fact]
    public async Task RedirectHandler_WhenAuthorizationHeaderUsesDifferentCase_ShouldNotForwardIt()
    {
        var inner = new RecordingHandler(request =>
            request.RequestUri!.AbsolutePath == "/start"
                ? CreateRedirect(HttpStatusCode.TemporaryRedirect, "https://example.com/next")
                : new HttpResponseMessage(HttpStatusCode.OK)
        );
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });
        var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/start");
        request.Headers.TryAddWithoutValidation("authorization", "Basic dTpw");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        inner.Requests[1].Headers.Contains("Authorization").Should().BeFalse();
    }

    [Fact]
    public async Task RedirectHandler_WhenRedirected_ShouldPreserveVersionAndOptions()
    {
        var tenantKey = new HttpRequestOptionsKey<string>("tenant");
        var inner = new RecordingHandler(request =>
            request.RequestUri!.AbsolutePath == "/start"
                ? CreateRedirect(HttpStatusCode.TemporaryRedirect, "https://example.com/next")
                : new HttpResponseMessage(HttpStatusCode.OK)
        );
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });
        var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/start")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        request.Options.Set(tenantKey, "contoso");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        inner.Requests[1].Version.Should().Be(HttpVersion.Version20);
        inner.Requests[1].VersionPolicy.Should().Be(HttpVersionPolicy.RequestVersionExact);
        inner.Requests[1].Options.TryGetValue(tenantKey, out var tenant).Should().BeTrue();
        tenant.Should().Be("contoso");
    }

    private static HttpResponseMessage CreateRedirect(HttpStatusCode statusCode, string location)
    {
        var response = new HttpResponseMessage(statusCode);
        response.Headers.Location = new Uri(location);
        return response;
    }

    private sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests.Add(request);
            return Task.FromResult(responder(request));
        }
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")]
    public async Task Create_WhenDestinationIsNonPublic_ShouldNotConnect(string host)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var client = new HttpClient(PublicNetworkHttpHandler.Create(s_localizer))
            {
                Timeout = TimeSpan.FromSeconds(10),
            };

            var act = () => client.GetAsync($"https://{host}:{port}/");

            await act.Should().ThrowAsync<HttpRequestException>();
            listener.Pending().Should().BeFalse();
        }
        finally
        {
            listener.Stop();
        }
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.4.1")]
    [InlineData("192.168.1.10")]
    [InlineData("169.254.169.254")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("64:ff9b::a00:1")]
    [InlineData("fd00::1")]
    [InlineData("192.0.2.1")]
    [InlineData("198.51.100.1")]
    [InlineData("203.0.113.1")]
    [InlineData("192.88.99.1")]
    [InlineData("2001:db8::1")]
    [InlineData("100::1")]
    [InlineData("3fff::1")]
    [InlineData("5f00::1")]
    [InlineData("::ffff:0:0:1")]
    [InlineData("64:ff9b:1::1")]
    public void IsPublicAddress_WhenAddressIsNonPublic_ShouldReturnFalse(string address)
    {
        PublicNetworkHttpHandler.IsPublicAddress(IPAddress.Parse(address)).Should().BeFalse();
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("64:ff9b::808:808")]
    public void IsPublicAddress_WhenAddressIsPublic_ShouldReturnTrue(string address)
    {
        PublicNetworkHttpHandler.IsPublicAddress(IPAddress.Parse(address)).Should().BeTrue();
    }
}
