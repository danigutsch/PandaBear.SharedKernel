using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>The few native calls the recovery override needs, on top of the shared Technitium session.</summary>
internal sealed class DnsRecoveryApi(TechnitiumApi api)
{
    /// <summary>Reads each zone's name, type and whether it is disabled.</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The response is incomplete.</exception>
    internal async Task<IReadOnlyDictionary<string, (string Type, bool Disabled)>> Zones(CancellationToken ct)
    {
        var response = await api.Post("zones/list", [], ct).ConfigureAwait(false);
        var zones = new Dictionary<string, (string Type, bool Disabled)>(StringComparer.Ordinal);
        foreach (var item in Items(response, "zones"))
        {
            zones[PrimaryDnsZone.CanonicalName(Text(item, "name"))] = (Text(item, "type"), (bool?)item["disabled"] ?? false);
        }

        return zones;
    }

    /// <summary>Reads every record of a zone: the type of each, and the parsed address records.</summary>
    /// <param name="zone">The zone to read.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The response is incomplete.</exception>
    internal async Task<(IReadOnlyList<string> Types, IReadOnlyList<AuthoritativeDnsRecord?> Addresses)> Read(string zone, CancellationToken ct)
    {
        var response = await api.Post("zones/records/get", new() { ["domain"] = zone, ["zone"] = zone, ["listZone"] = "true" }, ct).ConfigureAwait(false);
        var items = Items(response, "records").ToArray();
        return ([.. items.Select(static item => Text(item, "type"))], [.. items.Where(static item => Text(item, "type") == "A").Select(Address)]);
    }

    /// <summary>Creates the missing child zone.</summary>
    /// <param name="zone">The zone name.</param>
    /// <param name="ct">Cancels the request.</param>
    internal async Task Create(string zone, CancellationToken ct) => await api.Create(zone, ct).ConfigureAwait(false);

    /// <summary>Confirms that a zone the listing did not show does not exist.</summary>
    /// <param name="zone">The child zone name.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="TechnitiumPrivilegeRefusal">The zone exists but the account may not view it.</exception>
    internal async Task ConfirmAbsent(string zone, CancellationToken ct) => await api.ConfirmAbsent(zone, ct).ConfigureAwait(false);

    /// <summary>Adds the record, or replaces <paramref name="current"/> with it.</summary>
    /// <param name="zone">The zone name.</param>
    /// <param name="desired">The record to hold.</param>
    /// <param name="current">The record that is replaced, or <see langword="null"/> to add.</param>
    /// <param name="ct">Cancels the request.</param>
    internal async Task Write(string zone, AuthoritativeDnsRecord desired, AuthoritativeDnsRecord? current, CancellationToken ct)
        => await api.Write(zone, desired, current, ct).ConfigureAwait(false);

    private static AuthoritativeDnsRecord? Address(JsonObject item)
    {
        var address = (string?)item["rData"]?["ipAddress"];
        if (address is null || (int?)item["ttl"] is not { } ttl)
        {
            return null;
        }

        var comment = ((string?)item["comments"])?.Trim();
        return new(PrimaryDnsZone.CanonicalName(Text(item, "name")), new DnsAddressData(address), ttl, (bool?)item["disabled"] ?? false, string.IsNullOrEmpty(comment) ? null : comment);
    }

    private static IEnumerable<JsonObject> Items(JsonObject response, string key)
        => (response["response"]?[key]?.AsArray() ?? throw Invalid()).Select(static x => x?.AsObject() ?? throw Invalid());

    private static string Text(JsonObject node, string key) => (string?)node[key] ?? throw Invalid();

    private static InvalidDataException Invalid() => new("Incomplete DNS administration response.");
}
