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
        var observed = new List<(HttpStatusCode Status, bool SameOrigin)>();
        var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/start");
        request.Options.Set(
            PublicNetworkRedirectHandler.RedirectObserverKey,
            (status, sameOrigin) => observed.Add((status, sameOrigin))
        );

        var act = () => invoker.SendAsync(request, CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>();
        inner.Requests.Should().HaveCount(1);
        observed.Should().Equal((HttpStatusCode.Found, false));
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
        var observed = new List<(HttpStatusCode Status, bool SameOrigin)>();
        var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/start");
        request.Options.Set(
            PublicNetworkRedirectHandler.RedirectObserverKey,
            (status, sameOrigin) => observed.Add((status, sameOrigin))
        );

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        response.StatusCode.Should().Be(HttpStatusCode.Found);
        inner.Requests.Should().HaveCount(6);
        observed.Should().HaveCount(6);
        observed.Should().OnlyContain(redirect => redirect.Status == HttpStatusCode.Found && redirect.SameOrigin);
    }

    [Fact]
    public async Task RedirectHandler_WhenPostIsRedirectedWithFound_ShouldSendGetWithoutAuthorization()
    {
        var inner = new RecordingHandler(request =>
            request.RequestUri!.AbsolutePath == "/start"
                ? CreateRedirect(HttpStatusCode.Found, "https://other.example.com/next")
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
                ? CreateRedirect(HttpStatusCode.TemporaryRedirect, "https://other.example.com/next")
                : new HttpResponseMessage(HttpStatusCode.OK)
        );
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });
        var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/start");
        request.Headers.TryAddWithoutValidation("authorization", "Basic dTpw");

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        inner.Requests[1].Headers.Contains("Authorization").Should().BeFalse();
    }

    [Theory]
    [InlineData("/next", true)]
    [InlineData("https://EXAMPLE.com:443/next", true)]
    [InlineData("https://other.example.com/next", false)]
    [InlineData("https://example.com:8443/next", false)]
    public async Task RedirectHandler_WhenRedirected_ShouldForwardAuthorizationOnlyToSameOrigin(
        string location,
        bool shouldForward
    )
    {
        var inner = new RecordingHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath != "/start")
            {
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            var redirect = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
            redirect.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
            return redirect;
        });
        using var invoker = new HttpMessageInvoker(new PublicNetworkRedirectHandler(s_localizer) { InnerHandler = inner });
        var authorization = new AuthenticationHeaderValue("Basic", "dTpw");
        var request = new HttpRequestMessage(HttpMethod.Get, "https://example.com/start")
        {
            Headers = { Authorization = authorization },
        };

        using var response = await invoker.SendAsync(request, CancellationToken.None);

        inner.Requests[1].Headers.Authorization.Should().Be(shouldForward ? authorization : null);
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
            using var client = new HttpClient(
                PublicNetworkHttpHandler.Create(s_localizer, OutboundTargetAllowlist.Empty.AllowsPublicDestination)
            )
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

    [Fact]
    public void OutboundTargetAllowlist_Parse_WhenEntryIsInvalid_ShouldThrow()
    {
        var act = () => OutboundTargetAllowlist.Parse("ntfy.home.lan,not a host!", s_localizer);

        act.Should().Throw<InvalidOperationException>().WithMessage("*not a host!*");
    }

    [Theory]
    [InlineData("10.0.0.0/24", "lan.example", "10.0.0.5", true)]
    [InlineData("10.0.0.0/24", "lan.example", "10.0.1.5", false)]
    [InlineData("192.168.1.20", "lan.example", "192.168.1.20", true)]
    [InlineData("ntfy.home.lan", "NTFY.home.lan", "192.168.1.20", true)]
    [InlineData("ntfy.home.lan", "other.home.lan", "192.168.1.20", false)]
    [InlineData("fd12::/16", "lan.example", "fd12::5", true)]
    [InlineData("fd12::/16", "lan.example", "fd00::1", false)]
    [InlineData("bridge.simplefin.org", "bridge.simplefin.org", "104.26.2.104", true)]
    [InlineData("169.254.0.0/16", "lan.example", "169.254.169.254", false)]
    [InlineData("fd00:ec2::254", "lan.example", "fd00:ec2::254", false)]
    [InlineData("0.0.0.0/0", "lan.example", "::ffff:169.254.169.254", false)]
    [InlineData("0.0.0.0/0", "lan.example", "64:ff9b::a9fe:a9fe", false)]
    [InlineData("127.0.0.0/8", "lan.example", "127.0.0.1", false)]
    [InlineData("localhost", "localhost", "127.0.0.1", false)]
    [InlineData("*", "example.com", "8.8.8.8", true)]
    [InlineData("*", "lan.example", "10.0.0.5", true)]
    [InlineData("*", "localhost", "127.0.0.1", false)]
    [InlineData("*", "metadata.example", "169.254.169.254", false)]
    public void OutboundTargetAllowlist_Allows_ShouldMatchOnlyAllowedTargetsOutsideSanityBlocklist(
        string configuration,
        string host,
        string address,
        bool expected
    )
    {
        OutboundTargetAllowlist.Parse(configuration, s_localizer)
            .Allows(host, IPAddress.Parse(address))
            .Should()
            .Be(expected);
    }

    [Theory]
    [InlineData("", "8.8.8.8", "example.com", true)]
    [InlineData("", "192.168.1.20", "lan.example", false)]
    [InlineData("192.168.1.20", "192.168.1.20", "lan.example", true)]
    [InlineData("192.168.0.0/16", "192.168.1.20", "lan.example", true)]
    [InlineData("lan.example", "192.168.1.20", "lan.example", true)]
    [InlineData("*", "192.168.1.20", "lan.example", true)]
    [InlineData("*", "169.254.169.254", "metadata.example", false)]
    [InlineData("*", "127.0.0.1", "localhost", false)]
    [InlineData("*", "192.31.196.1", "special.example", false)]
    public void OutboundTargetAllowlist_AllowsNotificationDestination_ShouldSecurePrivateAddresses(
        string configuration,
        string address,
        string host,
        bool expected
    )
    {
        OutboundTargetAllowlist.Parse(configuration, s_localizer)
            .AllowsNotificationDestination(host, IPAddress.Parse(address))
            .Should()
            .Be(expected);
    }

    [Theory]
    [InlineData("bridge.simplefin.org", "104.26.2.104", true)]
    [InlineData("BETA-BRIDGE.simplefin.org", "2606:4700:20::681a:268", true)]
    [InlineData("bridge.simplefin.org", "127.0.0.1", false)]
    [InlineData("example.com", "8.8.8.8", false)]
    [InlineData("example.com", "192.31.196.1", false)]
    [InlineData("8.8.8.8", "8.8.8.8", false)]
    public void OutboundTargetAllowlist_DefaultBridgeConfiguration_ShouldDenyPublicAddressesOutsideBridgeHosts(
        string host,
        string address,
        bool expected
    )
    {
        OutboundTargetAllowlist.Parse("bridge.simplefin.org,beta-bridge.simplefin.org", s_localizer)
            .Allows(host, IPAddress.Parse(address))
            .Should()
            .Be(expected);
    }

    [Fact]
    public async Task Create_WhenDestinationIsSanityBlockedButAllowlisted_ShouldNotConnect()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var client = new HttpClient(
                PublicNetworkHttpHandler.Create(
                    s_localizer,
                    OutboundTargetAllowlist.Parse("127.0.0.1", s_localizer).Allows
                )
            )
            {
                Timeout = TimeSpan.FromSeconds(10),
            };

            var act = () => client.GetAsync($"https://127.0.0.1:{port}/");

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
    [InlineData("127.255.255.254")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("64:ff9b::7f00:1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.100.100.200")]
    [InlineData("fe80::1")]
    [InlineData("fd00:ec2::254")]
    [InlineData("64:ff9b::a9fe:a9fe")]
    [InlineData("0.0.0.0")]
    [InlineData("0.1.2.3")]
    [InlineData("::")]
    [InlineData("224.0.0.1")]
    [InlineData("ff02::1")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    public void IsSanityBlocked_WhenAddressIsNeverValid_ShouldReturnTrue(string address)
    {
        PublicNetworkHttpHandler.IsSanityBlocked(IPAddress.Parse(address)).Should().BeTrue();
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("192.31.196.1")]
    [InlineData("2606:4700::1111")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.4.1")]
    [InlineData("192.168.1.10")]
    [InlineData("fd00::1")]
    [InlineData("::ffff:192.168.1.10")]
    public void IsSanityBlocked_WhenAddressIsUsable_ShouldReturnFalse(string address)
    {
        PublicNetworkHttpHandler.IsSanityBlocked(IPAddress.Parse(address)).Should().BeFalse();
    }

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.4.1")]
    [InlineData("192.168.1.10")]
    [InlineData("::ffff:192.168.1.10")]
    [InlineData("64:ff9b::c0a8:10a")]
    [InlineData("fd00::1")]
    public void IsInternalAddress_WhenAddressIsPrivate_ShouldReturnTrue(string address)
    {
        PublicNetworkHttpHandler.IsInternalAddress(IPAddress.Parse(address)).Should().BeTrue();
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("192.31.196.1")]
    [InlineData("100.64.0.1")]
    [InlineData("2001:db8::1")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("fd00:ec2::254")]
    [InlineData("64:ff9b::a9fe:a9fe")]
    public void IsInternalAddress_WhenAddressIsNotPrivate_ShouldReturnFalse(string address)
    {
        PublicNetworkHttpHandler.IsInternalAddress(IPAddress.Parse(address)).Should().BeFalse();
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("64:ff9b::808:808")]
    [InlineData("2606:4700::1111")]
    public void IsPublicAddress_WhenAddressIsPublic_ShouldReturnTrue(string address)
    {
        PublicNetworkHttpHandler.IsPublicAddress(IPAddress.Parse(address)).Should().BeTrue();
    }

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("192.168.1.10")]
    [InlineData("fd00::1")]
    [InlineData("::ffff:10.0.0.5")]
    [InlineData("64:ff9b::a00:5")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("192.31.196.1")]
    [InlineData("192.0.2.1")]
    [InlineData("198.18.0.1")]
    [InlineData("203.0.113.5")]
    [InlineData("2002:0a00:0005::1")]
    [InlineData("2001:db8::1")]
    public void IsPublicAddress_WhenAddressIsNotPublic_ShouldReturnFalse(string address)
    {
        PublicNetworkHttpHandler.IsPublicAddress(IPAddress.Parse(address)).Should().BeFalse();
    }

    [Theory]
    [InlineData("ntfy.home.lan", "ntfy.home.lan", "10.0.0.5")]
    [InlineData("ntfy.home.lan", "ntfy.home.lan", "192.168.1.20")]
    [InlineData("ntfy.home.lan", "ntfy.home.lan", "fd00::1")]
    [InlineData("10.0.0.5", "lan.example", "10.0.0.5")]
    [InlineData("fd00::/8", "lan.example", "fd00::1")]
    [InlineData("*", "lan.example", "10.0.0.5")]
    [InlineData("*", "lan.example", "fd00::1")]
    [InlineData("*", "lan.example", "100.64.1.1")]
    [InlineData("*", "metadata.example", "169.254.169.254")]
    [InlineData("*", "localhost", "127.0.0.1")]
    [InlineData("bridge.simplefin.org", "bridge.simplefin.org", "127.0.0.1")]
    [InlineData("bridge.simplefin.org", "example.com", "8.8.8.8")]
    public void OutboundTargetAllowlist_AllowsPublicDestination_ShouldRejectNonPublicAddresses(
        string configuration,
        string host,
        string address
    )
    {
        OutboundTargetAllowlist.Parse(configuration, s_localizer)
            .AllowsPublicDestination(host, IPAddress.Parse(address))
            .Should()
            .BeFalse();
    }

    [Theory]
    [InlineData("bridge.simplefin.org", "bridge.simplefin.org", "104.26.2.104")]
    [InlineData("*", "example.com", "8.8.8.8")]
    [InlineData("8.8.8.8", "8.8.8.8", "8.8.8.8")]
    public void OutboundTargetAllowlist_AllowsPublicDestination_ShouldAllowListedPublicAddresses(
        string configuration,
        string host,
        string address
    )
    {
        OutboundTargetAllowlist.Parse(configuration, s_localizer)
            .AllowsPublicDestination(host, IPAddress.Parse(address))
            .Should()
            .BeTrue();
    }
}
