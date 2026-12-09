using System.Net.WebSockets;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Confirms the authenticated owner and updates core location over Home Assistant's native WebSocket API.</summary>
internal static class HomeAssistantOwner
{
    /// <summary>Authenticates and confirms the owner before sending any requested location update.</summary>
    /// <exception cref="InvalidDataException">Authentication, owner confirmation or the requested update was refused.</exception>
    internal static async Task Confirm(HomeAssistantSite site, string token, bool update, CancellationToken ct)
    {
        var endpoint = new UriBuilder(site.Origin) { Scheme = site.Origin.Scheme == "https" ? "wss" : "ws", Port = site.Origin.Port, Path = "/api/websocket" };
        using var socket = new ClientWebSocket();
        using var handler = DnsRecordOperator.Transport();
        using var transport = new HttpMessageInvoker(handler, disposeHandler: false);
        await socket.ConnectAsync(endpoint.Uri, transport, ct).ConfigureAwait(false);
        var session = new ApplianceSessionProtocol("home-assistant", new ApplianceJsonSocket(socket));
        var auth = await session.Execute(new JsonObject { ["op"] = "authenticate", ["token"] = token }, ct).ConfigureAwait(false);
        if (auth["ok"]?.GetValue<bool>() != true)
        { throw Refused(); }
        var user = await Call(session, "auth/current_user", [], ct).ConfigureAwait(false);
        if (user?["is_owner"]?.GetValue<bool>() != true)
        { throw Refused(); }
        if (update)
        { await Call(session, "config/core/update", site.Location, ct).ConfigureAwait(false); }
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, ct).ConfigureAwait(false);
    }

    private static async Task<JsonNode?> Call(ApplianceSessionProtocol session, string type, JsonObject fields, CancellationToken ct)
    {
        var reply = await session.Execute(new JsonObject { ["op"] = "call", ["method"] = type, ["params"] = fields.DeepClone() }, ct).ConfigureAwait(false);
        return (bool?)reply["ok"] == true ? reply["result"] : throw Refused();
    }

    private static InvalidDataException Refused() => new("Home Assistant did not confirm the owner or the requested operation.");
}
