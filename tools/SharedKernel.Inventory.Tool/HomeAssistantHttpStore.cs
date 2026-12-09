using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads and stages the appliance's HTTP settings, which only three native WebSocket commands own: there is no REST route and no file that Home Assistant still reads.</summary>
internal static class HomeAssistantHttpStore
{
    private const string Read = "http/config";
    private const string Configure = "http/config/configure";
    private const string Promote = "http/config/promote";

    // Bookkeeping that the store keeps on every config; it is answered by the read and rejected by the configure.
    private static readonly string[] Meta = ["created_at", "error", "error_message"];

    /// <summary>Reads the stored configurations.</summary>
    /// <exception cref="InvalidDataException">The appliance refused the read or answered without a stable configuration.</exception>
    internal static async Task<HomeAssistantHttpState> Get(HomeAssistantSession session, CancellationToken ct)
    {
        var answer = await session.Call(Read, [], ct).ConfigureAwait(false) as JsonObject ?? throw Invalid();
        return answer["stable"] is JsonObject stable && answer["pending"] is null or JsonObject
            ? new(stable, answer["pending"] as JsonObject) : throw Invalid();
    }

    /// <summary>Builds the whole configuration to send: the declared settings laid over the stored ones, because a configure replaces rather than patches.</summary>
    internal static JsonObject Payload(JsonObject stable, JsonObject settings)
    {
        var payload = new JsonObject();
        foreach (var (key, value) in stable.Where(field => !Meta.Contains(field.Key)))
        {
            payload[key] = value?.DeepClone();
        }

        foreach (var (key, value) in settings)
        {
            payload[key] = value?.DeepClone();
        }

        return payload;
    }

    /// <summary>Tells whether the stored configuration already carries every declared setting; an address and the network the appliance normalises it into are the same setting.</summary>
    internal static bool InStep(JsonObject stable, JsonObject settings)
        => settings.All(field => stable[field.Key] is { } stored && field.Value is { } declared ? JsonNode.DeepEquals(Normalise(stored), Normalise(declared)) : stable[field.Key] is null && field.Value is null);

    /// <summary>Stages the configuration as a trial. The appliance answers whether it restarts into it.</summary>
    /// <exception cref="InvalidDataException">The appliance refused the configuration.</exception>
    internal static async Task<bool> Stage(HomeAssistantSession session, JsonObject payload, CancellationToken ct)
    {
        var answer = await session.Call(Configure, new JsonObject { ["config"] = payload }, ct).ConfigureAwait(false) as JsonObject;
        return answer?["restart"] is JsonValue flag && flag.TryGetValue<bool>(out var restart) && restart;
    }

    /// <summary>Confirms the staged trial before its automatic revert.</summary>
    /// <exception cref="InvalidDataException">The appliance refused the confirmation.</exception>
    internal static async Task Confirm(HomeAssistantSession session, CancellationToken ct)
        => _ = await session.Call(Promote, [], ct).ConfigureAwait(false);

    private static JsonNode Normalise(JsonNode node)
    {
        if (node is JsonArray items)
        {
            return new JsonArray([.. items.OfType<JsonNode>().Select(Normalise)]);
        }

        return node is JsonValue value && value.TryGetValue<string>(out var text) && !text.Contains('/', StringComparison.Ordinal) && IPAddress.TryParse(text, out var address)
            ? JsonValue.Create(address + "/" + (address.GetAddressBytes().Length * 8).ToString(CultureInfo.InvariantCulture))
            : node.DeepClone();
    }

    private static InvalidDataException Invalid() => new("The native Home Assistant response was incomplete or refused.");
}
