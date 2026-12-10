using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>A bounded plan for the declared primary zones. Externally owned records are reported and preserved.</summary>
internal sealed class DnsRecordPlan
{
    /// <summary>Gets the primary zones that need to be created.</summary>
    internal List<string> MissingZones { get; } = [];

    /// <summary>Gets zones with a different native ownership type.</summary>
    internal List<(string Zone, string Actual)> WrongTypes { get; } = [];

    /// <summary>Gets declared records that need to be created.</summary>
    internal List<(string Zone, AuthoritativeDnsRecord Record)> Missing { get; } = [];

    /// <summary>Gets current and replacement records for a bounded update.</summary>
    internal List<(string Zone, AuthoritativeDnsRecord Current, AuthoritativeDnsRecord Desired)> Drifted { get; } = [];

    /// <summary>Gets the records already in the declared state.</summary>
    internal List<(string Zone, AuthoritativeDnsRecord Record)> Matching { get; } = [];

    /// <summary>Gets managed owners with multiple native records of the declared type.</summary>
    internal List<(string Zone, AuthoritativeDnsRecord Record)> Ambiguous { get; } = [];

    /// <summary>Gets externally managed records and any reasoned exceptions.</summary>
    internal List<(string Zone, AuthoritativeDnsRecord Record, string? Reason)> Unmanaged { get; } = [];

    /// <summary>Gets whether the plan can act on its records unambiguously.</summary>
    internal bool Safe => WrongTypes.Count == 0 && Ambiguous.Count == 0;

    /// <summary>Gets whether all declared records and their metadata already match.</summary>
    internal bool Converged => Safe && MissingZones.Count == 0 && Missing.Count == 0 && Drifted.Count == 0;

    /// <summary>Gets whether the native zone also contains only declared or explicitly allowed records.</summary>
    internal bool Authoritative => Converged && Unmanaged.All(item => item.Reason is not null);

    /// <summary>Compares all selected zones before authorizing any changes.</summary>
    internal static async Task<DnsRecordPlan> Read(TechnitiumApi api, IReadOnlyList<PrimaryDnsZone> zones, CancellationToken ct)
    {
        var native = await api.Zones(ct).ConfigureAwait(false);
        var plan = new DnsRecordPlan();
        foreach (var zone in zones)
        {
            if (!native.TryGetValue(zone.Name, out var type))
            {
                await api.ConfirmAbsent(zone.Name, ct).ConfigureAwait(false);
                plan.MissingZones.Add(zone.Name);
                plan.Missing.AddRange(zone.Records.Select(record => (zone.Name, record)));
            }
            else if (type != "Primary")
            {
                plan.WrongTypes.Add((zone.Name, type));
            }
            else
            {
                plan.Compare(zone, await api.Records(zone.Name, ct).ConfigureAwait(false));
            }
        }

        return plan;
    }

    /// <summary>Creates missing zones and records and updates only the identified current records.</summary>
    /// <exception cref="InvalidDataException">Zone ownership or a managed record set is ambiguous.</exception>
    internal async Task Apply(TechnitiumApi api, CancellationToken ct)
    {
        if (!Safe)
        {
            throw new InvalidDataException("A zone type or record set has ambiguous ownership.");
        }

        foreach (var zone in MissingZones)
        {
            await api.Create(zone, ct).ConfigureAwait(false);
        }

        foreach (var (zone, desired) in Missing)
        {
            await api.Write(zone, desired, null, ct).ConfigureAwait(false);
        }

        foreach (var (zone, current, desired) in Drifted)
        {
            await api.Write(zone, desired, current, ct).ConfigureAwait(false);
        }
    }

    private void Compare(PrimaryDnsZone zone, IReadOnlyList<AuthoritativeDnsRecord> records)
    {
        var live = records.ToLookup(record => (record.Name, record.Data.Type));
        var declared = zone.Records.ToDictionary(record => (record.Name, record.Data.Type));
        foreach (var (key, desired) in declared)
        {
            var set = live[key].ToArray();
            if (set.Length == 0)
            {
                Missing.Add((zone.Name, desired));
            }
            else if (set.Length > 1)
            {
                Ambiguous.Add((zone.Name, desired));
            }
            else if (set[0] == desired)
            {
                Matching.Add((zone.Name, desired));
            }
            else
            {
                Drifted.Add((zone.Name, set[0], desired));
            }
        }

        foreach (var record in records.Where(record => !declared.ContainsKey((record.Name, record.Data.Type))))
        {
            var rule = zone.AllowUnmanaged.FirstOrDefault(item => item.Matches(record.Name, record.Data.Type));
            Unmanaged.Add((zone.Name, record, rule?.Reason));
        }
    }
}
