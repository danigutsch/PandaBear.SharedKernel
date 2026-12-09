using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reassembles Microsoft WebSocket text messages before parsing their UTF-8 payload.</summary>
internal sealed class ApplianceJsonSocket(WebSocket socket)
{
    /// <summary>Receives one complete bounded JSON message. The framework handles ping and pong controls.</summary>
    /// <exception cref="InvalidDataException">The peer closed, returned binary data or exceeded the message limit.</exception>
    internal async Task<JsonObject> Receive(CancellationToken ct)
    {
        var buffer = new byte[8192];
        using var contents = new MemoryStream();
        try
        {
            ValueWebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
                if (result.MessageType != WebSocketMessageType.Text || contents.Length + result.Count > ApplianceControllerPipe.MaximumBytes)
                {
                    throw new InvalidDataException("The appliance returned an invalid WebSocket message.");
                }

                await contents.WriteAsync(buffer.AsMemory(0, result.Count), ct).ConfigureAwait(false);
            }
            while (!result.EndOfMessage);

            return ApplianceControllerPipe.Parse(contents.GetBuffer().AsSpan(0, (int)contents.Length));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            CryptographicOperations.ZeroMemory(contents.GetBuffer());
        }
    }

    /// <summary>Sends one text command with cancellation and no credential-bearing diagnostics.</summary>
    /// <exception cref="InvalidDataException">The request exceeds the supported message size.</exception>
    internal async Task Send(JsonObject message, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(message.ToJsonString());
        try
        {
            if (bytes.Length > ApplianceControllerPipe.MaximumBytes)
            {
                throw new InvalidDataException("Oversized appliance request.");
            }

            await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
