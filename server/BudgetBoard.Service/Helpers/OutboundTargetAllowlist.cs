using System.Net;
using System.Net.Sockets;
using BudgetBoard.Service.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.Service.Helpers;

/// <summary>
/// Admin-configured exceptions to the outbound address policy. Entries are IP addresses, CIDR ranges, hostnames,
/// or <c>*</c> to allow every address outside the sanity blocklist.
/// </summary>
public sealed class OutboundTargetAllowlist
{
    public const string ConfigurationKey = "ALLOWED_OUTBOUND_TARGETS";
    public const string AllowAllEntry = "*";

    public static readonly OutboundTargetAllowlist Empty = new([], [], allowAll: false);

    private readonly IPNetwork[] _networks;
    private readonly HashSet<string> _hostnames;
    private readonly bool _allowAll;

    private OutboundTargetAllowlist(IPNetwork[] networks, HashSet<string> hostnames, bool allowAll)
    {
        _networks = networks;
        _hostnames = hostnames;
        _allowAll = allowAll;
    }

    public bool IsEmpty => !_allowAll && _networks.Length == 0 && _hostnames.Count == 0;

    public bool AllowsAll => _allowAll;

    /// <summary>
    /// Parses a comma-separated list. Throws for any entry that is not <c>*</c>, an IP address, CIDR range, or hostname.
    /// </summary>
    public static OutboundTargetAllowlist Parse(
        string? value,
        IStringLocalizer<ResponseStrings> localizer
    )
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Empty;
        }

        var networks = new List<IPNetwork>();
        var hostnames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allowAll = false;
        foreach (
            var entry in value.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            )
        )
        {
            if (entry == AllowAllEntry)
            {
                allowAll = true;
            }
            else if (IPAddress.TryParse(entry, out var address))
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
                    localizer["InvalidOutboundTargetError", entry]
                );
            }
        }

        return new OutboundTargetAllowlist(networks.ToArray(), hostnames, allowAll);
    }

    /// <summary>
    /// Returns true when the admin allowed this destination. Sanity-blocked addresses are rejected even when allowed.
    /// Webhook destinations use this check. Credential-bearing destinations use <see cref="AllowsPublicDestination"/>.
    /// </summary>

    public bool Allows(string host, IPAddress address)
    {
        var normalized = PublicNetworkHttpHandler.Normalize(address);
        if (PublicNetworkHttpHandler.IsSanityBlocked(normalized))
        {
            return false;
        }

        return _allowAll
            || _hostnames.Contains(host)
            || _networks.Any(network => network.Contains(normalized));
    }

    /// <summary>
    /// Returns true only for public addresses that the admin allowed. Internal and special-purpose addresses are
    /// rejected even when allowed or when <c>*</c> is set.
    /// </summary>
    public bool AllowsPublicDestination(string host, IPAddress address) =>
        PublicNetworkHttpHandler.IsPublicAddress(address) && Allows(host, address);

    /// <summary>
    /// Returns true for notification destinations that may be connected to. Public destinations are allowed by
    /// default; internal destinations require an explicit allowlist entry. Sanity-blocked and special-purpose
    /// addresses are always rejected.
    /// </summary>
    public bool AllowsNotificationDestination(string host, IPAddress address)
    {
        if (PublicNetworkHttpHandler.IsPublicAddress(address))
        {
            return true;
        }

        return PublicNetworkHttpHandler.IsInternalAddress(address) && Allows(host, address);
    }


    public override string ToString()
    {
        var entries = new List<string>();
        if (_allowAll)
        {
            entries.Add(AllowAllEntry);
        }

        entries.AddRange(_networks.Select(network => network.ToString()));
        entries.AddRange(_hostnames);
        return string.Join(", ", entries);
    }
}
