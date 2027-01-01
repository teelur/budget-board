using System.Net;
using System.Net.Sockets;
using BudgetBoard.Service.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.Service.Helpers;

public static class PublicNetworkHttpHandler
{
    // Never valid outbound destinations, even when listed in ALLOWED_OUTBOUND_TARGETS.
    private static readonly IPNetwork[] s_sanityBlockedNetworks =
    [
        IPNetwork.Parse("0.0.0.0/8"), // "This network", including the unspecified address
        IPNetwork.Parse("127.0.0.0/8"), // Loopback, which reaches this app's own container or host
        IPNetwork.Parse("169.254.0.0/16"), // Link-local, including cloud metadata endpoints
        IPNetwork.Parse("100.100.100.200/32"), // Alibaba Cloud metadata
        IPNetwork.Parse("224.0.0.0/4"), // Multicast
        IPNetwork.Parse("240.0.0.0/4"), // Reserved, including the limited broadcast address
        IPNetwork.Parse("::/128"), // Unspecified
        IPNetwork.Parse("::1/128"), // Loopback
        IPNetwork.Parse("fe80::/10"), // Link-local
        IPNetwork.Parse("fd00:ec2::254/128"), // AWS IPv6 metadata
        IPNetwork.Parse("ff00::/8"), // Multicast
    ];

    // Private networks. IsPublicAddress excludes these, so credential-bearing destinations never reach them.
    private static readonly IPNetwork[] s_internalNetworks =
    [
        IPNetwork.Parse("10.0.0.0/8"), // RFC 1918
        IPNetwork.Parse("172.16.0.0/12"), // RFC 1918
        IPNetwork.Parse("192.168.0.0/16"), // RFC 1918
        IPNetwork.Parse("fc00::/7"), // Unique local
        IPNetwork.Parse("fec0::/10"), // Deprecated site-local
    ];

    // Special-purpose ranges that are not public destinations. Only IsPublicAddress checks these.
    private static readonly IPNetwork[] s_specialPurposeNetworks =
    [
        IPNetwork.Parse("100.64.0.0/10"), // Carrier-grade NAT
        IPNetwork.Parse("192.0.0.0/24"), // IETF protocol assignments
        IPNetwork.Parse("192.0.2.0/24"), // Documentation
        IPNetwork.Parse("192.31.196.0/24"), // AS112
        IPNetwork.Parse("192.52.193.0/24"), // AMT
        IPNetwork.Parse("192.88.99.0/24"), // Deprecated 6to4 relay anycast
        IPNetwork.Parse("192.175.48.0/24"), // AS112
        IPNetwork.Parse("198.18.0.0/15"), // Benchmarking
        IPNetwork.Parse("198.51.100.0/24"), // Documentation
        IPNetwork.Parse("203.0.113.0/24"), // Documentation
        IPNetwork.Parse("2002::/16"), // Deprecated 6to4, which embeds IPv4 addresses
        IPNetwork.Parse("100::/64"), // Discard-only
        IPNetwork.Parse("2001:2::/48"), // Benchmarking
        IPNetwork.Parse("2001:db8::/32"), // Documentation
    ];

    private static readonly IPNetwork s_nat64Network = IPNetwork.Parse("64:ff9b::/96");

    /// <param name="isAllowed">Decides whether a resolved address may be connected to. Receives the requested host.</param>
    public static HttpMessageHandler Create(
        IStringLocalizer<ResponseStrings> responseLocalizer,
        Func<string, IPAddress, bool> isAllowed
    ) =>
        new PublicNetworkRedirectHandler(responseLocalizer)
        {
            InnerHandler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                ConnectCallback = (context, cancellationToken) =>
                    AddressFilteredConnector.ConnectAsync(
                        context,
                        isAllowed,
                        responseLocalizer,
                        cancellationToken
                    ),
            },
        };

    public static bool IsSanityBlocked(IPAddress address)
    {
        var normalized = Normalize(address);
        return s_sanityBlockedNetworks.Any(network => network.Contains(normalized));
    }

    public static bool IsInternalAddress(IPAddress address)
    {
        var normalized = Normalize(address);
        return !IsSanityBlocked(normalized)
            && s_internalNetworks.Any(network => network.Contains(normalized));
    }

    /// <summary>
    /// Returns true only for addresses that are not sanity-blocked, internal, or special-purpose.
    /// </summary>
    public static bool IsPublicAddress(IPAddress address)
    {
        var normalized = Normalize(address);
        return !IsSanityBlocked(normalized)
            && !s_internalNetworks.Any(network => network.Contains(normalized))
            && !s_specialPurposeNetworks.Any(network => network.Contains(normalized));
    }

    public static IPAddress Normalize(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            return address.MapToIPv4();
        }

        // NAT64 gateways forward these addresses to the embedded IPv4 address, so check that address instead.
        if (address.AddressFamily == AddressFamily.InterNetworkV6 && s_nat64Network.Contains(address))
        {
            return new IPAddress(address.GetAddressBytes().AsSpan(12, 4));
        }

        return address;
    }
}

/// <summary>
/// Follows redirects one hop at a time so each target must use HTTPS. Every hop still connects through
/// <see cref="PublicNetworkHttpHandler"/>, which blocks non-public addresses.
/// </summary>
public sealed class PublicNetworkRedirectHandler(IStringLocalizer<ResponseStrings> responseLocalizer) : DelegatingHandler
{
    private const int MaxRedirects = 5;
    public static readonly HttpRequestOptionsKey<Action<HttpStatusCode, bool>> RedirectObserverKey =
        new("PublicNetworkRedirectObserver");

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        // Checked before the first hop so credentials on the initial request are never sent over plaintext HTTP.
        if (request.RequestUri?.Scheme != Uri.UriSchemeHttps)
        {
            throw new HttpRequestException(responseLocalizer["HttpsRequiredError"]);
        }

        var current = request;
        try
        {
            for (var redirectCount = 0; ; redirectCount++)
            {
                var response = await base.SendAsync(current, cancellationToken);
                if (!IsRedirect(response))
                {
                    return response;
                }

                if (request.Options.TryGetValue(RedirectObserverKey, out var observer))
                {
                    var source = current.RequestUri!;
                    var sameOrigin = Uri.TryCreate(source, response.Headers.Location, out var target)
                        && IsSameOrigin(source, target);
                    observer(response.StatusCode, sameOrigin);
                }

                if (redirectCount == MaxRedirects)
                {
                    return response;
                }

                HttpRequestMessage next;
                try
                {
                    next = CreateRedirectRequest(current, response);
                }
                finally
                {
                    response.Dispose();
                }

                if (!ReferenceEquals(current, request))
                {
                    current.Dispose();
                }

                current = next;
            }
        }
        finally
        {
            if (!ReferenceEquals(current, request))
            {
                current.Dispose();
            }
        }
    }

    private static bool IsRedirect(HttpResponseMessage response) =>
        response.Headers.Location is not null
        && response.StatusCode
            is HttpStatusCode.MovedPermanently
                or HttpStatusCode.Found
                or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect
                or HttpStatusCode.PermanentRedirect;

    private static bool IsSameOrigin(Uri source, Uri target) =>
        source.Scheme.Equals(target.Scheme, StringComparison.OrdinalIgnoreCase)
        && source.IdnHost.Equals(target.IdnHost, StringComparison.OrdinalIgnoreCase)
        && source.Port == target.Port;

    private HttpRequestMessage CreateRedirectRequest(
        HttpRequestMessage current,
        HttpResponseMessage response
    )
    {
        var target = new Uri(current.RequestUri!, response.Headers.Location!);
        if (target.Scheme != Uri.UriSchemeHttps)
        {
            throw new HttpRequestException(responseLocalizer["RedirectNonHttpsBlockedError"]);
        }

        // Matches HttpClient's default: 301, 302, and 303 turn into GET. Authorization is only forwarded on the same origin.
        var method = response.StatusCode
            is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
            ? HttpMethod.Get
            : current.Method;
        if (method != HttpMethod.Get && current.Content is not null)
        {
            throw new HttpRequestException(responseLocalizer["RedirectRequestBodyUnsupportedError"]);
        }

        var next = new HttpRequestMessage(method, target)
        {
            Version = current.Version,
            VersionPolicy = current.VersionPolicy,
        };
        foreach (var option in current.Options)
        {
            next.Options.Set(new HttpRequestOptionsKey<object?>(option.Key), option.Value);
        }

        var keepAuthorization = IsSameOrigin(current.RequestUri!, target);
        foreach (var header in current.Headers)
        {
            if (keepAuthorization || !header.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
            {
                next.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return next;
    }
}
