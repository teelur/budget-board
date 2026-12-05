using System.Net;
using System.Net.Sockets;
using BudgetBoard.Service.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.Service.Helpers;

/// <summary>
/// Connects to the first resolved address that <paramref name="isAllowed"/> accepts. Each caller supplies its own policy.
/// </summary>
public static class AddressFilteredConnector
{
    public static async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context,
        Func<string, IPAddress, bool> isAllowed,
        IStringLocalizer<ResponseStrings> responseLocalizer,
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
            if (!isAllowed(host, address))
            {
                continue;
            }

            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            var ownershipTransferred = false;
            try
            {
                socket.NoDelay = true;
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

        throw new HttpRequestException(responseLocalizer["NoAllowedAddressError"]);
    }
}
