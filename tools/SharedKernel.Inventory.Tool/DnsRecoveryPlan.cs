using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>What one override needs: whether its child zone is missing, the record held now and whether it already is the declared one.</summary>
/// <param name="Zone">The child zone, which is the overridden name itself.</param>
/// <param name="Create">Whether the child zone does not exist yet.</param>
/// <param name="Record">The record the override must hold.</param>
/// <param name="Current">The record held now, or <see langword="null"/> when the zone is missing.</param>
internal sealed record DnsRecoveryPlan(string Zone, bool Create, AuthoritativeDnsRecord Record, AuthoritativeDnsRecord? Current)
{
    /// <summary>Gets a value indicating whether the server already holds exactly the declared record.</summary>
    public bool Converged => !Create && Current == Record;

    /// <summary>Reads the server and refuses anything that is not an enabled primary child zone that holds only the recovery's own record.</summary>
    /// <param name="api">The native session.</param>
    /// <param name="record">The record the override must hold; its name is the child zone.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <exception cref="DnsRecoveryRefusal">The zone is not an enabled primary zone, or holds a record that the recovery does not own.</exception>
    public static async Task<DnsRecoveryPlan> Read(DnsRecoveryApi api, AuthoritativeDnsRecord record, CancellationToken ct)
    {
        var zone = record.Name;
        var zones = await api.Zones(ct).ConfigureAwait(false);
        if (!zones.TryGetValue(zone, out var native))
        {
            await api.ConfirmAbsent(zone, ct).ConfigureAwait(false);
            return new(zone, true, record, null);
        }

        if (native.Type != "Primary" || native.Disabled)
        {
            throw new DnsRecoveryRefusal("The recovery child zone must be an enabled Primary zone; refusing to convert it.");
        }

        var (types, addresses) = await api.Read(zone, ct).ConfigureAwait(false);
        if (types.Any(static type => type is not ("SOA" or "NS" or "A")) || addresses.Count != 1 || addresses[0] is not { } current
            || current.Name != zone || current.Comments != record.Comments)
        {
            throw new DnsRecoveryRefusal("The child zone holds a record that the recovery does not own; refusing to overwrite it.");
        }

        return new(zone, false, record, current);
    }

    /// <summary>Creates the zone and the record, or replaces the held record, and then reads the server again.</summary>
    /// <param name="api">The native session.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <returns>The plan read after the change.</returns>
    /// <exception cref="DnsRecoveryRefusal">The zone or its records are not the recovery's own.</exception>
    /// <exception cref="ReadbackMismatchException">The server does not hold the declared record after the change.</exception>
    public async Task<DnsRecoveryPlan> Apply(DnsRecoveryApi api, CancellationToken ct)
    {
        if (Create)
        {
            await api.Create(Zone, ct).ConfigureAwait(false);
            await api.Write(Zone, Record, null, ct).ConfigureAwait(false);
        }
        else if (!Converged)
        {
            await api.Write(Zone, Record, Current, ct).ConfigureAwait(false);
        }

        var final = await Read(api, Record, ct).ConfigureAwait(false);
        return final.Converged ? final : throw new ReadbackMismatchException("DNS read-back did not match the recovery target.");
    }
}
