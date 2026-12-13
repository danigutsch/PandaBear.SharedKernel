using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Runs a persistent Microsoft WebSocket client under one local controller process.</summary>
internal static class ApplianceSessionHost
{
    /// <summary>Connects using platform certificate and hostname verification and serves local requests until EOF or cancellation.</summary>
    internal static async Task<int> Run(string protocol, Uri endpoint, TimeSpan timeout, string? bundle, Stream input, Stream output, CancellationToken ct)
    {
        using var socket = new ClientWebSocket();
        try
        {
            using var trust = ApplianceCertificateTrust.Open(bundle);
            using (var opening = Deadline(timeout, ct))
            {
                await socket.ConnectAsync(endpoint, trust.Invoker, opening.Token).ConfigureAwait(false);
                await ApplianceControllerPipe.Write(output, new JsonObject { ["ok"] = true, ["ready"] = true }, opening.Token).ConfigureAwait(false);
            }

            var session = new ApplianceSessionProtocol(protocol, new ApplianceJsonSocket(socket));
            while (await ApplianceControllerPipe.Read(input, ct).ConfigureAwait(false) is { } command)
            {
                using var operation = Deadline(timeout, ct);
                if (command["op"]?.GetValue<string>() == "close")
                {
                    break;
                }

                var reply = await session.Execute(command, operation.Token).ConfigureAwait(false);
                await ApplianceControllerPipe.Write(output, reply, operation.Token).ConfigureAwait(false);
                if (reply["error"]?.GetValue<string>() == "authentication")
                {
                    return ToolExitCodes.NoResult;
                }
            }

            using var closing = Deadline(timeout, ct);
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, closing.Token).ConfigureAwait(false);
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or WebSocketException or JsonException or InvalidOperationException or OperationCanceledException or InvalidDataException)
        {
            socket.Abort();
            if (!ct.IsCancellationRequested)
            {
                using var reporting = Deadline(timeout, ct);
                await ApplianceControllerPipe.Write(output, ApplianceSessionProtocol.Failure(error is OperationCanceledException ? "timeout" : "transport"), reporting.Token).ConfigureAwait(false);
            }

            return ToolExitCodes.NoResult;
        }
    }

    private static CancellationTokenSource Deadline(TimeSpan timeout, CancellationToken ct)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        return deadline;
    }
}
