using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares independent nonrecursive TCP observations from the selected primary and secondary listeners.</summary>
internal static class DnsTransferObservation
{
    /// <summary>Returns the zones whose independent serial or declared data have yet to converge.</summary>
    internal static async Task<HashSet<string>> Pending(IReadOnlyList<PrimaryDnsZone> zones, AuthoritativeDnsReadback primary, AuthoritativeDnsReadback secondary, CancellationToken ct)
    {
        var pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var zone in zones)
        {
            if (!await Matches(zone, primary, secondary, ct).ConfigureAwait(false))
            {
                pending.Add(zone.Name);
            }
        }

        return pending;
    }

    /// <summary>Requires the same stable SOA serial and all declared records at the authority and its transferred copy.</summary>
    internal static async Task<bool> Matches(PrimaryDnsZone zone, AuthoritativeDnsReadback primary, AuthoritativeDnsReadback secondary, CancellationToken ct)
    {
        if (await primary.Serial(zone.Name, ct).ConfigureAwait(false) is not { } expected
            || await secondary.Serial(zone.Name, ct).ConfigureAwait(false) != expected)
        {
            return false;
        }

        foreach (var record in zone.Records)
        {
            if (!await primary.Verify(zone.Name, record, ct).ConfigureAwait(false) || !await secondary.Verify(zone.Name, record, ct).ConfigureAwait(false))
            {
                return false;
            }
        }

        return await primary.Serial(zone.Name, ct).ConfigureAwait(false) == expected
            && await secondary.Serial(zone.Name, ct).ConfigureAwait(false) == expected;
    }
}
