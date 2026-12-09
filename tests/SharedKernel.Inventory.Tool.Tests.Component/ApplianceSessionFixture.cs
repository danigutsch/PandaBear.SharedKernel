using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs a real framework WebSocket peer and a framed controller client on loopback.</summary>
internal static class ApplianceSessionFixture
{
    /// <summary>Exchanges framed commands with an isolated WebSocket service over an ephemeral loopback port.</summary>
    internal static async Task<List<JsonObject>> Run(string protocol, string[] commands, Func<WebSocket, CancellationToken, Task> respond)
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
        using var input = new MemoryStream();
        using var output = new MemoryStream();
        foreach (var command in commands)
        {
            await ApplianceControllerPipe.Write(input, JsonNode.Parse(command)!.AsObject(), ct);
        }

        input.Position = 0;
        await Task.WhenAll(
            ApplianceSessionHost.Run(protocol, new Uri($"ws://127.0.0.1:{port}/api/websocket"), TimeSpan.FromSeconds(5), null, input, output, ct),
            Serve(listener, respond, ct));
        output.Position = 0;
        var responses = new List<JsonObject>();
        while (await ApplianceControllerPipe.Read(output, ct) is { } reply)
        {
            responses.Add(reply);
        }

        return responses;
    }

    private static async Task Serve(HttpListener listener, Func<WebSocket, CancellationToken, Task> respond, CancellationToken ct)
    {
        var request = await listener.GetContextAsync().WaitAsync(ct);
        using var server = (await request.AcceptWebSocketAsync(null)).WebSocket;
        await respond(server, ct);
        try
        {
            _ = await server.ReceiveAsync(new byte[64].AsMemory(), ct);
        }
        catch (WebSocketException)
        {
            // A protocol refusal aborts the client before a close acknowledgement.
        }
    }

    /// <summary>Sends two fragments, splitting a multibyte character whenever one is present.</summary>
    internal static async Task Send(WebSocket socket, string text, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var split = Array.IndexOf(bytes, (byte)0xC3);
        split = split < 0 ? bytes.Length / 2 : split + 1;
        await socket.SendAsync(bytes.AsMemory(0, split), WebSocketMessageType.Text, false, ct);
        await socket.SendAsync(bytes.AsMemory(split), WebSocketMessageType.Text, true, ct);
    }
}
