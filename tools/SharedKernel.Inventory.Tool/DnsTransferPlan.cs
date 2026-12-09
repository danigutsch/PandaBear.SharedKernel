using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>Readonly snapshot of transfer settings and owner types for every declared zone.</summary>
/// <param name="PrimaryKeyMatches">The primary holds the desired TSIG credentials.</param>
/// <param name="SecondaryKeyMatches">The secondary holds the desired TSIG credentials.</param>
/// <param name="Zones">All declared zone observations from both roles.</param>
internal sealed record DnsTransferPlan(bool PrimaryKeyMatches, bool SecondaryKeyMatches, IReadOnlyList<DnsTransferZone> Zones)
{
    /// <summary>Indicates that a declared zone has incompatible ownership or is disabled.</summary>
    internal bool Blocked => Zones.Any(zone => zone.Blocked);

    /// <summary>Indicates matching keys and native transfer configuration for every zone.</summary>
    internal bool Ready => PrimaryKeyMatches && SecondaryKeyMatches
        && Zones.All(zone => !zone.Blocked && !zone.ConfigurePrimary && !zone.CreateSecondary && !zone.ConfigureSecondary && !zone.Resync);

    /// <summary>Preflights both servers and the complete zone set before any transfer mutations.</summary>
    internal static async Task<DnsTransferPlan> Read(IReadOnlyList<PrimaryDnsZone> zones, DnsTransferPair pair, string key,
        TechnitiumApi primary, TechnitiumApi secondary, CancellationToken ct)
    {
        var primaryMatches = await DnsTransferKeys.Replacement(primary, pair.KeyName, key, ct).ConfigureAwait(false) is null;
        var secondaryMatches = await DnsTransferKeys.Replacement(secondary, pair.KeyName, key, ct).ConfigureAwait(false) is null;
        var authorities = await DnsTransferZone.Zones(primary, ct).ConfigureAwait(false);
        var copies = await DnsTransferZone.Zones(secondary, ct).ConfigureAwait(false);
        var plans = new List<DnsTransferZone>(zones.Count);
        foreach (var zone in zones)
        {
            plans.Add(await DnsTransferZone.Read(zone.Name, pair, primary, secondary, authorities, copies, ct).ConfigureAwait(false));
        }

        return new(primaryMatches, secondaryMatches, plans);
    }

    /// <summary>Requests a refresh only for a correctly owned and configured secondary copy.</summary>
    internal async Task<bool> Resync(TechnitiumApi secondary, IReadOnlySet<string> pending, CancellationToken ct)
    {
        var changed = false;
        foreach (var zone in Zones.Where(x => !x.Blocked && !x.CreateSecondary && !x.ConfigureSecondary && !x.ConfigurePrimary && (x.Resync || pending.Contains(x.Name))))
        {
            await secondary.Post("zones/resync", new() { ["zone"] = zone.Name }, ct).ConfigureAwait(false);
            changed = true;
        }

        return changed;
    }

    /// <summary>Reports actionable drift categories while keeping native records and key material private.</summary>
    internal async Task<int> Report(TextWriter output, bool verified, bool changed, int? pending, CancellationToken ct)
    {
        var report = new JsonObject
        {
            ["verified"] = verified,
            ["changed"] = changed,
            ["zones"] = Zones.Count,
            ["blocked_zones"] = Zones.Count(x => x.Blocked),
            ["primary_key_matches"] = PrimaryKeyMatches,
            ["secondary_key_matches"] = SecondaryKeyMatches,
            ["primary_settings_drift"] = Zones.Count(x => x.ConfigurePrimary),
            ["missing_secondaries"] = Zones.Count(x => x.CreateSecondary),
            ["secondary_settings_drift"] = Zones.Count(x => x.ConfigureSecondary),
            ["secondary_sync_failed"] = Zones.Count(x => x.Resync),
            ["notify_warnings"] = Zones.Count(x => x.NotifyWarning),
            ["authoritative_zones_pending"] = pending
        };
        await output.WriteLineAsync(report.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
        return verified ? 0 : 1;
    }
}
