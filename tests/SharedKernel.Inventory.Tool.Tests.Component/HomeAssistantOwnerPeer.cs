using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the native owner session against a scripted framework WebSocket peer on loopback.</summary>
internal static class HomeAssistantOwnerPeer
{
    /// <summary>Returns whether the owner session was refused and every message the peer received.</summary>
    internal static async Task<(bool ThrewRefusal, List<JsonObject> Messages)> Exchange(bool update, string greeting, string user, string? change)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        var ct = deadline.Token;
        using var ports = new TcpListener(IPAddress.Loopback, 0);
        ports.Start();
        var port = ((IPEndPoint)ports.LocalEndpoint).Port;
        ports.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var location = new JsonObject { ["latitude"] = 42.34567m, ["longitude"] = -98.45678m, ["elevation"] = 35, ["country"] = "US", ["time_zone"] = "America/Chicago" };
        var site = new HomeAssistantSite(new Uri($"http://127.0.0.1:{port}/"), "emergency", "Declared site owner", "en", "OWNER_CREDENTIAL", location);
        var messages = new List<JsonObject>();
        var client = Confirm(site, update, ct);
        await Task.WhenAll(client, Serve(listener, messages, [greeting, user, change], ct));
        return (await client, messages);
    }

    private static async Task<bool> Confirm(HomeAssistantSite site, bool update, CancellationToken ct)
    {
        try
        {
            await HomeAssistantOwner.Confirm(site, "fixture-grant", update, ct);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    private static async Task Serve(HttpListener listener, List<JsonObject> messages, string?[] script, CancellationToken ct)
    {
        var request = await listener.GetContextAsync().WaitAsync(ct);
        using var socket = (await request.AcceptWebSocketAsync(null)).WebSocket;
        var peer = new ApplianceJsonSocket(socket);
        try
        {
            await ApplianceSessionFixture.Send(socket, """{"type":"auth_required"}""", ct);
            messages.Add(await peer.Receive(ct));
            await ApplianceSessionFixture.Send(socket, $$"""{"type":"{{script[0]}}"}""", ct);
            foreach (var reply in script.Skip(1))
            {
                messages.Add(await peer.Receive(ct));
                if (reply is null)
                {
                    break;
                }

                await ApplianceSessionFixture.Send(socket, reply, ct);
            }

            _ = await socket.ReceiveAsync(new byte[64].AsMemory(), ct);
        }
        catch (Exception exception) when (exception is WebSocketException or InvalidDataException)
        {
            // A refusal ends the client session before the remaining scripted replies are requested.
        }
    }
}
