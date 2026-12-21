using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Correlates native Home Assistant or middleware replies across a single authenticated connection.</summary>
internal sealed class ApplianceSessionProtocol(string protocol, ApplianceJsonSocket peer)
{
    private long nextId;
    private bool authenticated;

    /// <summary>Executes one controller operation within its complete deadline.</summary>
    /// <exception cref="InvalidDataException">The controller or appliance omitted required protocol fields.</exception>
    public async Task<JsonObject> Execute(JsonObject request, CancellationToken ct)
    {
        if (request["op"]?.GetValue<string>() == "authenticate" && protocol == "home-assistant" && !authenticated)
        {
            var token = request["token"]?.GetValue<string>() ?? throw new InvalidDataException("Missing authentication input.");
            var greeting = await peer.Receive(ct).ConfigureAwait(false);
            if (greeting["type"]?.GetValue<string>() != "auth_required")
            {
                throw new InvalidDataException("Unexpected authentication greeting.");
            }

            await peer.Send(new JsonObject { ["type"] = "auth", ["access_token"] = token }, ct).ConfigureAwait(false);
            var reply = await peer.Receive(ct).ConfigureAwait(false);
            authenticated = reply["type"]?.GetValue<string>() == "auth_ok";
            return authenticated ? Success(null) : Failure("authentication");
        }

        if (request["op"]?.GetValue<string>() != "call" || protocol == "home-assistant" && !authenticated)
        {
            throw new InvalidDataException("Invalid controller operation.");
        }

        var method = request["method"]?.GetValue<string>() ?? throw new InvalidDataException("Missing operation name.");
        nextId = checked(nextId + 1);
        var payload = protocol == "home-assistant" ? HomeAssistantRequest(method, request["params"]) : MiddlewareRequest(method, request["params"]);
        await peer.Send(payload, ct).ConfigureAwait(false);
        return await Reply(ct).ConfigureAwait(false);
    }

    /// <summary>Encodes one generic failure without including credential-bearing third-party message text.</summary>
    public static JsonObject Failure(string reason) => new() { ["ok"] = false, ["error"] = reason };

    private static JsonObject Refusal(JsonNode? error)
    {
        var reply = Failure("rejected");
        if (error is JsonObject fields && fields["code"] is JsonValue code)
        {
            if (code.TryGetValue<long>(out var number))
            {
                reply["code"] = number;
            }
            else if (code.TryGetValue<string>(out var name) && name is "invalid_info" or "invalid_format" or "unknown_command" or "unauthorized" or "not_found" or "not_supported")
            {
                reply["code"] = name;
            }
        }

        return reply;
    }

    private static JsonObject Success(JsonNode? result) => new() { ["ok"] = true, ["result"] = result?.DeepClone() };

    /// <exception cref="InvalidDataException">The command must contain a parameter object.</exception>
    private JsonObject HomeAssistantRequest(string method, JsonNode? parameters)
    {
        var fields = parameters?.DeepClone() as JsonObject ?? throw new InvalidDataException("Invalid command parameters.");
        fields["id"] = nextId;
        fields["type"] = method;
        return fields;
    }

    /// <exception cref="InvalidDataException">The call must contain a parameter array.</exception>
    private JsonObject MiddlewareRequest(string method, JsonNode? parameters)
        => new() { ["id"] = nextId, ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = parameters?.DeepClone() as JsonArray ?? throw new InvalidDataException("Invalid middleware parameters.") };

    /// <exception cref="InvalidDataException">A correlated response is missing native protocol fields.</exception>
    private async Task<JsonObject> Reply(CancellationToken ct)
    {
        while (true)
        {
            var message = await peer.Receive(ct).ConfigureAwait(false);
            if (message["id"] is not JsonValue id || !id.TryGetValue<long>(out var value) || value != nextId)
            {
                continue;
            }

            if (protocol == "home-assistant")
            {
                if (message["type"]?.GetValue<string>() != "result")
                {
                    continue;
                }

                return message["success"]?.GetValue<bool>() == true ? Success(message["result"]) : Refusal(message["error"]);
            }

            if (message["jsonrpc"]?.GetValue<string>() != "2.0" || !message.ContainsKey("result") && !message.ContainsKey("error"))
            {
                throw new InvalidDataException("Invalid middleware response.");
            }

            return message.ContainsKey("error") ? Refusal(message["error"]) : Success(message["result"]);
        }
    }
}
