using System.Net;
using System.Net.Sockets;

namespace BudgetBoard.Service.Helpers;

/// <summary>
/// Admin-configured exceptions to the outbound address policy. Entries are IP addresses, CIDR ranges, or hostnames.
/// </summary>
public sealed class OutboundTargetAllowlist
{
    public const string ConfigurationKey = "ALLOWED_OUTBOUND_TARGETS";

    public static readonly OutboundTargetAllowlist Empty = new([], []);

    private readonly IPNetwork[] _networks;
    private readonly HashSet<string> _hostnames;

    private OutboundTargetAllowlist(IPNetwork[] networks, HashSet<string> hostnames)
    {
        _networks = networks;
        _hostnames = hostnames;
    }

    public bool IsEmpty => _networks.Length == 0 && _hostnames.Count == 0;

    /// <summary>
    /// Parses a comma-separated list. Throws for any entry that is not an IP address, CIDR range, or hostname.
    /// </summary>
    public static OutboundTargetAllowlist Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Empty;
        }

        var networks = new List<IPNetwork>();
        var hostnames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (
            var entry in value.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            )
        )
        {
            if (IPAddress.TryParse(entry, out var address))
            {
                networks.Add(
                    new IPNetwork(
                        address,
                        address.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32
                    )
                );
            }
            else if (IPNetwork.TryParse(entry, out var network))
            {
                networks.Add(network);
            }
            else if (Uri.CheckHostName(entry) == UriHostNameType.Dns)
            {
                hostnames.Add(entry);
            }
            else
            {
                throw new InvalidOperationException(
                    $"Invalid {ConfigurationKey} entry '{entry}'. Use an IP address, a CIDR range, or a hostname."
                );
            }
        }

        return new OutboundTargetAllowlist(networks.ToArray(), hostnames);
    }

    /// <summary>
    /// Returns true when the admin allowed this destination. Sanity-blocked addresses are rejected even when listed.
    /// </summary>
    public bool Allows(string host, IPAddress address)
    {
        var normalized = PublicNetworkHttpHandler.Normalize(address);
        if (PublicNetworkHttpHandler.IsSanityBlocked(normalized))
        {
            return false;
        }

        return _hostnames.Contains(host) || _networks.Any(network => network.Contains(normalized));
    }

    public override string ToString() =>
        string.Join(", ", _networks.Select(network => network.ToString()).Concat(_hostnames));
}
