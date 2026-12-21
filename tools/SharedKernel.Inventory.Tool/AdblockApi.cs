using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads and changes Technitium blocking settings, local zone entries and the server's own resolver over an open administration session.</summary>
internal sealed class AdblockApi(TechnitiumApi api, int maximumNodes = 100_000)
{
    /// <summary>Reads settings, block-list statistics and every entry of both local zones.</summary>
    /// <exception cref="InvalidDataException">A native response is incomplete or has an unexpected shape.</exception>
    public async Task<AdblockState> Read(CancellationToken ct)
    {
        var settings = await Object("settings/get", [], ct).ConfigureAwait(false);
        var zones = await BlockListZones(ct).ConfigureAwait(false);
        var allowed = await Entries("allowed", ct).ConfigureAwait(false);
        var blocked = await Entries("blocked", ct).ConfigureAwait(false);
        return new(Boolean(settings["enableBlocking"]), Text(settings["blockingType"]), Strings(settings["blockListUrls"]), Strings(settings["blockingBypassList"]),
            zones, Text(settings["blockListNextUpdatedOn"]) is { Length: > 0 } stamp ? stamp : null, allowed, blocked);
    }

    /// <summary>Sets all four blocking settings, replacing the server's URL and bypass lists with the declared ones.</summary>
    /// <remarks>The literal <c>false</c> clears a native list.</remarks>
    public async Task SetBlocking(AdblockDeclaration site, CancellationToken ct)
        => _ = await api.Post("settings/set", new()
        {
            ["enableBlocking"] = site.Enabled ? "true" : "false",
            ["blockListUrls"] = site.Urls.Count > 0 ? string.Join(',', site.Urls) : "false",
            ["blockingType"] = site.BlockingType,
            ["blockingBypassList"] = site.Bypass.Count > 0 ? string.Join(',', site.Bypass) : "false"
        }, ct).ConfigureAwait(false);

    /// <summary>Adds one name to the allowed or blocked zone.</summary>
    public async Task AddEntry(string kind, string name, CancellationToken ct)
        => _ = await api.Post(kind + "/add", new() { ["domain"] = name }, ct).ConfigureAwait(false);

    /// <summary>Starts a block-list download.</summary>
    public async Task ForceUpdate(CancellationToken ct)
        => _ = await api.Post("settings/forceUpdateBlockLists", [], ct).ConfigureAwait(false);

    /// <summary>Reads the number of domains loaded from the downloaded block lists.</summary>
    /// <exception cref="InvalidDataException">The statistics are incomplete.</exception>
    public async Task<int> BlockListZones(CancellationToken ct)
    {
        var response = await Object("dashboard/stats/get", [], ct).ConfigureAwait(false);
        return response["stats"] is JsonObject stats ? (int?)stats["blockListZones"] ?? 0 : throw Invalid();
    }

    /// <summary>Resolves an A record through the server itself.</summary>
    /// <exception cref="InvalidDataException">The answer is incomplete.</exception>
    public async Task<AdblockAnswer> Resolve(string name, CancellationToken ct)
    {
        var response = await Object("dnsClient/resolve", new() { ["server"] = "this-server", ["domain"] = name, ["type"] = "A" }, ct).ConfigureAwait(false);
        var result = response["result"] as JsonObject ?? throw Invalid();
        var answers = result["Answer"] is null ? [] : result["Answer"] as JsonArray ?? throw Invalid();
        var addresses = answers.Select(answer => (string?)answer?["RDATA"]?["IPAddress"]).OfType<string>().Where(address => address.Length > 0);
        return new((string?)result["RCODE"] ?? "", answers.Count, [.. addresses]);
    }

    // The server collapses single-child chains, so the landed domain can be deeper than the requested one: trust the response.
    private async Task<IReadOnlyList<string>> Entries(string kind, CancellationToken ct)
    {
        var entries = new SortedSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push("");
        while (pending.TryPop(out var domain))
        {
            var response = await Object(kind + "/list", new() { ["domain"] = domain }, ct).ConfigureAwait(false);
            var landed = Name((string?)response["domain"]);
            if (!visited.Add(landed))
            {
                continue;
            }

            if (visited.Count > maximumNodes)
            {
                throw Invalid();
            }

            if (landed.Length > 0 && response["records"] is JsonArray { Count: > 0 })
            {
                entries.Add(landed);
            }

            foreach (var child in Strings(response["zones"]).Select(value => Name(value)).Where(child => child.Length > 0 && !visited.Contains(child)))
            {
                pending.Push(child);
            }
        }

        return [.. entries];
    }

    private async Task<JsonObject> Object(string path, Dictionary<string, string> fields, CancellationToken ct)
    {
        var reply = await api.Post(path, fields, ct).ConfigureAwait(false);
        return reply["response"] as JsonObject ?? throw Invalid();
    }

    private static string Name(string? value) => PrimaryDnsZone.CanonicalName(value ?? "");

    private static string Text(JsonNode? node) => node is null ? "" : (string?)node ?? throw Invalid();

    private static bool Boolean(JsonNode? node) => node is not null && ((bool?)node ?? throw Invalid());

    private static List<string> Strings(JsonNode? node)
        => node is null ? [] : node is JsonArray items ? [.. items.Select(item => (string?)item ?? throw Invalid())] : throw Invalid();

    private static InvalidDataException Invalid() => new("Incomplete DNS administration response.");
}
