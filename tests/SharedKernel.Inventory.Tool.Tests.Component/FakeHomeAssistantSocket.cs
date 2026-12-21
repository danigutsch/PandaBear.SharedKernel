using System.Net.WebSockets;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The WebSocket half of the in-memory appliance: authentication, the current user and the native account commands.</summary>
internal static class FakeHomeAssistantSocket
{
    /// <summary>Serves one authenticated connection until the client closes it.</summary>
    public static async Task Serve(HttpContext context, FakeHomeAssistant appliance, CancellationToken ct)
    {
        using var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
        var peer = new ApplianceJsonSocket(socket);
        try
        {
            await ApplianceSessionFixture.Send(socket, """{"type":"auth_required"}""", ct).ConfigureAwait(false);
            var auth = await peer.Receive(ct).ConfigureAwait(false);
            var user = appliance.Authenticate((string?)auth["access_token"]);
            await ApplianceSessionFixture.Send(socket, user is null ? """{"type":"auth_invalid"}""" : """{"type":"auth_ok"}""", ct).ConfigureAwait(false);
            while (user is not null)
            {
                var request = await peer.Receive(ct).ConfigureAwait(false);
                var reply = appliance.Command(user, (string)request["type"]!, request);
                await ApplianceSessionFixture.Send(socket, Result((long)request["id"]!, reply), ct).ConfigureAwait(false);
                if (appliance.DropAfter == (string)request["type"]!)
                {
                    // WHY: a reset can discard a reply the client has not read yet, so the drop waits for the client's next frame.
                    _ = await socket.ReceiveAsync(new byte[64].AsMemory(), ct).ConfigureAwait(false);
                    socket.Abort();
                    return;
                }
            }
        }
        catch (Exception exception) when (exception is WebSocketException or InvalidDataException or OperationCanceledException)
        {
            // The client closed its output, which ends the session.
        }
    }

    private static string Result(long id, JsonNode? reply)
        => (reply is null
            ? new JsonObject { ["id"] = id, ["type"] = "result", ["success"] = false, ["error"] = new JsonObject { ["code"] = "unauthorized", ["message"] = "private upstream text" } }
            : new JsonObject { ["id"] = id, ["type"] = "result", ["success"] = true, ["result"] = reply }).ToJsonString();
}
