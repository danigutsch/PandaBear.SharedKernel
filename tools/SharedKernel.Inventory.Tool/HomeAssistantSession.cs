using System.Net.WebSockets;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>One authenticated WebSocket session of the declared account that carries several native commands.</summary>
internal sealed class HomeAssistantSession : IAsyncDisposable
{
    private readonly ClientWebSocket socket;
    private readonly HttpMessageHandler handler;
    private readonly HttpMessageInvoker transport;
    private readonly ApplianceSessionProtocol protocol;

    private HomeAssistantSession()
    {
        socket = new ClientWebSocket();
        handler = DnsRecordOperator.Transport();
        transport = new HttpMessageInvoker(handler, disposeHandler: false);
        protocol = new ApplianceSessionProtocol("home-assistant", new ApplianceJsonSocket(socket));
    }

    /// <summary>Connects, authenticates with the grant and requires that the grant belongs to the declared account of the role, with exactly the privilege the role needs, before returning.</summary>
    /// <exception cref="InvalidDataException">Authentication failed or the appliance did not report the account.</exception>
    /// <exception cref="HomeAssistantRefusal">The account is not the declared one or its privilege does not fit the role.</exception>
    internal static async Task<HomeAssistantSession> Open(HomeAssistantSite site, string token, HomeAssistantRole role, CancellationToken ct)
    {
        var session = new HomeAssistantSession();
        try
        {
            await session.Connect(site, token, role, ct).ConfigureAwait(false);
            return session;
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Sends one native command and returns its result.</summary>
    /// <exception cref="InvalidDataException">The appliance refused the command.</exception>
    internal async Task<JsonNode?> Call(string type, JsonObject fields, CancellationToken ct)
    {
        var reply = await protocol.Execute(new JsonObject { ["op"] = "call", ["method"] = type, ["params"] = fields.DeepClone() }, ct).ConfigureAwait(false);
        return (bool?)reply["ok"] == true ? reply["result"] : throw Refused();
    }

    /// <summary>Closes the session without waiting for the peer.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException)
        {
            // The peer is already gone; every command has been acknowledged or refused by this point.
        }
        finally
        {
            socket.Dispose();
            transport.Dispose();
            handler.Dispose();
        }
    }

    private async Task Connect(HomeAssistantSite site, string token, HomeAssistantRole role, CancellationToken ct)
    {
        var endpoint = new UriBuilder(site.Origin) { Scheme = site.Origin.Scheme == "https" ? "wss" : "ws", Port = site.Origin.Port, Path = "/api/websocket" };
        await socket.ConnectAsync(endpoint.Uri, transport, ct).ConfigureAwait(false);
        var auth = await protocol.Execute(new JsonObject { ["op"] = "authenticate", ["token"] = token }, ct).ConfigureAwait(false);
        if ((bool?)auth["ok"] != true)
        {
            throw Refused();
        }

        var user = await Call("auth/current_user", [], ct).ConfigureAwait(false);
        if (HomeAssistantCaller.Refusal(user, site.Account(role), role) is { } refusal)
        {
            throw new HomeAssistantRefusal(refusal);
        }
    }

    private static InvalidDataException Refused() => new("Home Assistant did not confirm the requested operation.");
}
