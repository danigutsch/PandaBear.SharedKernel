using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Drift and ownership observed on both servers before mutating any declared zone.</summary>
/// <param name="Name">Declared canonical zone name.</param>
/// <param name="Blocked">The zone is disabled, missing on the primary or owned by another zone type.</param>
/// <param name="ConfigurePrimary">Primary transfer or notification configuration differs.</param>
/// <param name="CreateSecondary">The secondary does not hold a copy yet.</param>
/// <param name="ConfigureSecondary">The current secondary uses a different source, protocol or key.</param>
/// <param name="Resync">The native transfer is expired or failed.</param>
/// <param name="NotifyWarning">The primary reports a sticky notification failure.</param>
internal sealed record DnsTransferZone(string Name, bool Blocked, bool ConfigurePrimary, bool CreateSecondary, bool ConfigureSecondary, bool Resync, bool NotifyWarning)
{
    /// <summary>Checks exact upstream, native protocol, TSIG selection, transfer ACL, NOTIFY and native transfer health.</summary>
    public static async Task<DnsTransferZone> Read(string name, DnsTransferPair pair, TechnitiumApi primary, TechnitiumApi secondary,
        IReadOnlyDictionary<string, JsonNode> primaryZones, IReadOnlyDictionary<string, JsonNode> secondaryZones, CancellationToken ct)
    {
        secondaryZones.TryGetValue(name, out var copy);
        if (!primaryZones.TryGetValue(name, out var authority) || (string?)authority["type"] != "Primary" || Flag(authority, "disabled")
            || (copy is not null && ((string?)copy["type"] != "Secondary" || Flag(copy, "disabled"))))
        {
            return new(name, true, false, false, false, false, false);
        }

        var settings = await Options(primary, name, ct).ConfigureAwait(false);
        var configure = (string?)settings["zoneTransfer"] != "UseSpecifiedNetworkACL" || !ContainsAddress(settings, "zoneTransferNetworkACL", pair.SecondaryAddress, true)
            || !Values(settings, "zoneTransferTsigKeyNames").Contains(pair.KeyName, StringComparer.OrdinalIgnoreCase)
            || (string?)settings["notify"] != "SpecifiedNameServers" || !ContainsAddress(settings, "notifyNameServers", pair.SecondaryAddress, false);
        var warning = Flag(settings, "notifyFailed");
        if (copy is null)
        {
            return new(name, false, configure, true, false, false, warning);
        }

        var upstream = await Options(secondary, name, ct).ConfigureAwait(false);
        var sources = Values(upstream, "primaryNameServerAddresses");
        var wrongSource = sources is not [var address] || !IPAddress.TryParse(address, out var current) || !current.Equals(IPAddress.Parse(pair.PrimaryAddress))
            || (string?)upstream["primaryZoneTransferProtocol"] != "Tcp"
            || !string.Equals((string?)upstream["primaryZoneTransferTsigKeyName"], pair.KeyName, StringComparison.OrdinalIgnoreCase);
        return new(name, false, configure, false, wrongSource, Flag(copy, "isExpired") || Flag(copy, "syncFailed"), warning);
    }

    /// <summary>Reads the entire zone-type index, rejecting duplicate or unusable native identities.</summary>
    /// <exception cref="InvalidDataException">The native administration response is incomplete or invalid.</exception>
    public static async Task<Dictionary<string, JsonNode>> Zones(TechnitiumApi api, CancellationToken ct)
    {
        var json = await api.Post("zones/list", [], ct).ConfigureAwait(false);
        return (json["response"]?["zones"]?.AsArray() ?? throw new InvalidDataException("Missing DNS zone index."))
            .ToDictionary(item => ((string?)item?["name"] ?? throw new InvalidDataException("Missing zone name.")).TrimEnd('.'), item => item!, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Reconciles owned settings while keeping other zones outside the operation.</summary>
    public async Task Apply(DnsTransferPair pair, TechnitiumApi primary, TechnitiumApi secondary, CancellationToken ct)
    {
        if (ConfigurePrimary)
        {
            await primary.Post("zones/options/set", new()
            {
                ["zone"] = Name,
                ["zoneTransfer"] = "UseSpecifiedNetworkACL",
                ["zoneTransferNetworkACL"] = pair.SecondaryAddress,
                ["zoneTransferTsigKeyNames"] = pair.KeyName,
                ["notify"] = "SpecifiedNameServers",
                ["notifyNameServers"] = pair.SecondaryAddress
            }, ct).ConfigureAwait(false);
        }

        if (CreateSecondary)
        {
            await secondary.Post("zones/create", new()
            {
                ["zone"] = Name,
                ["type"] = "Secondary",
                ["primaryNameServerAddresses"] = pair.PrimaryAddress,
                ["zoneTransferProtocol"] = "Tcp",
                ["tsigKeyName"] = pair.KeyName
            }, ct).ConfigureAwait(false);
        }
        else if (ConfigureSecondary)
        {
            await secondary.Post("zones/options/set", new()
            {
                ["zone"] = Name,
                ["primaryNameServerAddresses"] = pair.PrimaryAddress,
                ["primaryZoneTransferProtocol"] = "Tcp",
                ["primaryZoneTransferTsigKeyName"] = pair.KeyName
            }, ct).ConfigureAwait(false);
        }
    }

    private static async Task<JsonObject> Options(TechnitiumApi api, string name, CancellationToken ct)
    {
        var reply = await api.Post("zones/options/get", new() { ["zone"] = name }, ct).ConfigureAwait(false);
        return reply["response"]?.AsObject()
            ?? throw new InvalidDataException("Missing DNS zone options.");
    }

    private static bool Flag(JsonNode node, string key) => (bool?)node[key] ?? throw new InvalidDataException("Missing DNS zone status.");

    private static string[] Values(JsonNode node, string key)
        => (node[key]?.AsArray() ?? throw new InvalidDataException("Missing DNS transfer options."))
            .Select(x => (string?)x ?? throw new InvalidDataException("Missing DNS transfer option value.")).ToArray();

    private static bool ContainsAddress(JsonNode node, string key, string address, bool acl)
    {
        var expected = IPAddress.Parse(address);
        var mask = address.Contains(':', StringComparison.Ordinal) ? "/128" : "/32";
        return Values(node, key).Any(value => IPAddress.TryParse(acl && value.EndsWith(mask, StringComparison.Ordinal)
            ? value[..^mask.Length] : value, out var candidate) && candidate.Equals(expected));
    }
}
