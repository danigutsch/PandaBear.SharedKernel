using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds native synthetic metadata and queues it on the independent administration transports.</summary>
internal static class DnsTransferStateFixture
{
    /// <summary>Paired native roles with separate management origins and authoritative listeners.</summary>
    internal static readonly DnsTransferPair Pair = new("http://primary.test:5380", "https://secondary.test:5443", "192.0.2.10", "192.0.2.12", "pair-key.test", "first", "second");

    /// <summary>Lists a native zone with the requested type and health.</summary>
    internal static Dictionary<string, JsonNode> Index(string type, bool disabled = false) => new()
    {
        ["lab.test"] = new JsonObject { ["type"] = type, ["disabled"] = disabled, ["isExpired"] = false, ["syncFailed"] = false }
    };

    /// <summary>Returns a configured synthetic primary.</summary>
    internal static JsonObject Primary() => new()
    {
        ["zoneTransfer"] = "UseSpecifiedNetworkACL",
        ["zoneTransferNetworkACL"] = new JsonArray(Pair.SecondaryAddress + "/32"),
        ["zoneTransferTsigKeyNames"] = new JsonArray(Pair.KeyName),
        ["notify"] = "SpecifiedNameServers",
        ["notifyNameServers"] = new JsonArray(Pair.SecondaryAddress),
        ["notifyFailed"] = false
    };

    /// <summary>Returns a secondary using the selected upstream.</summary>
    internal static JsonObject Secondary() => new()
    {
        ["primaryNameServerAddresses"] = new JsonArray(Pair.PrimaryAddress),
        ["primaryZoneTransferProtocol"] = "Tcp",
        ["primaryZoneTransferTsigKeyName"] = Pair.KeyName
    };

    /// <summary>Builds a synthetic transfer key entry.</summary>
    internal static JsonObject Key(string name, string secret, string algorithm) => new() { ["keyName"] = name, ["sharedSecret"] = secret, ["algorithmName"] = algorithm };

    /// <summary>Queues a native settings snapshot.</summary>
    internal static void Keys(TestHttpMessageHandler handler, params JsonObject[] keys)
        => Queue(handler, new() { ["tsigKeys"] = new JsonArray(keys.Select(x => x.DeepClone()).ToArray()) });

    /// <summary>Queues a successful bounded JSON response.</summary>
    internal static void Queue(TestHttpMessageHandler handler, JsonObject result)
        => handler.EnqueueJson(HttpStatusCode.OK, new JsonObject { ["status"] = "ok", ["response"] = result }.ToJsonString());

    /// <summary>Opens a disposable administrative transport.</summary>
    internal static HttpClient Client(TestHttpMessageHandler handler) => new(handler, false) { BaseAddress = new Uri("http://fixture.test") };
}
