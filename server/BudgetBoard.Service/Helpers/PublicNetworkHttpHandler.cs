using System.Net;
using System.Net.Sockets;

namespace BudgetBoard.Service.Helpers;

public static class PublicNetworkHttpHandler
{
    private static readonly IPNetwork[] s_nonPublicNetworks =
    [
        IPNetwork.Parse("0.0.0.0/8"),
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("100.64.0.0/10"),
        IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("169.254.0.0/16"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.0.0.0/24"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("198.18.0.0/15"),
        IPNetwork.Parse("224.0.0.0/3"),
        IPNetwork.Parse("::/96"),
        IPNetwork.Parse("2002::/16"),
        IPNetwork.Parse("fc00::/7"),
        IPNetwork.Parse("fe80::/10"),
        IPNetwork.Parse("fec0::/10"),
        IPNetwork.Parse("ff00::/8"),
    ];

    private static readonly IPNetwork s_nat64Network = IPNetwork.Parse("64:ff9b::/96");

    public static HttpMessageHandler Create() =>
        new PublicNetworkRedirectHandler
        {
            InnerHandler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                ConnectCallback = ConnectToPublicAddressAsync,
            },
        };

    public static bool IsPublicAddress(IPAddress address)
    {
        var normalized = Normalize(address);
        return !s_nonPublicNetworks.Any(network => network.Contains(normalized));
    }

    private static IPAddress Normalize(IPAddress address)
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

    private static async ValueTask<Stream> ConnectToPublicAddressAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken
    )
    {
        var host = context.DnsEndPoint.Host;
        IPAddress[] addresses = IPAddress.TryParse(host, out var literalAddress)
            ? [literalAddress]
            : await Dns.GetHostAddressesAsync(host, cancellationToken);
        SocketException? lastConnectionException = null;

        foreach (var address in addresses)
        {
            if (!IsPublicAddress(address))
            {
                continue;
            }

            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            var ownershipTransferred = false;
            try
            {
                await socket.ConnectAsync(
                    new IPEndPoint(address, context.DnsEndPoint.Port),
                    cancellationToken
                );
                var stream = new NetworkStream(socket, ownsSocket: true);
                ownershipTransferred = true;
                return stream;
            }
            catch (SocketException exception)
            {
                lastConnectionException = exception;
            }
            finally
            {
                if (!ownershipTransferred)
                {
                    socket.Dispose();
                }
            }
        }

        if (lastConnectionException is not null)
        {
            throw new HttpRequestException(null, lastConnectionException);
        }

        throw new HttpRequestException();
    }
}

/// <summary>
/// Follows redirects one hop at a time so each target must use HTTPS. Every hop still connects through
/// <see cref="PublicNetworkHttpHandler"/>, which blocks non-public addresses.
/// </summary>
public sealed class PublicNetworkRedirectHandler : DelegatingHandler
{
    private const int MaxRedirects = 5;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var current = request;
        for (var redirectCount = 0; ; redirectCount++)
        {
            var response = await base.SendAsync(current, cancellationToken);
            if (!IsRedirect(response) || redirectCount == MaxRedirects)
            {
                return response;
            }

            var next = CreateRedirectRequest(current, response);
            response.Dispose();
            if (!ReferenceEquals(current, request))
            {
                current.Dispose();
            }

            current = next;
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

    private static HttpRequestMessage CreateRedirectRequest(
        HttpRequestMessage current,
        HttpResponseMessage response
    )
    {
        var target = new Uri(current.RequestUri!, response.Headers.Location!);
        if (target.Scheme != Uri.UriSchemeHttps)
        {
            throw new HttpRequestException("Redirect to a non-HTTPS URL was blocked.");
        }

        // Matches HttpClient's default: 301, 302, and 303 turn into GET. Authorization is not forwarded to the target.
        var method = response.StatusCode
            is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
            ? HttpMethod.Get
            : current.Method;
        if (method != HttpMethod.Get && current.Content is not null)
        {
            throw new HttpRequestException("Redirects that keep a request body are not supported.");
        }

        var next = new HttpRequestMessage(method, target);
        foreach (var header in current.Headers)
        {
            if (header.Key != "Authorization")
            {
                next.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return next;
    }
}
