using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace SharedKernel.AI.Agents.Mcp;

/// <summary>Turns settings into a transport of the protocol, and an answer of the protocol into text.</summary>
internal static class McpWire
{
    /// <summary>Creates the transport to a server: its standard streams for a command, HTTP for an address.</summary>
    public static IClientTransport TransportTo(McpServerSettings settings) =>
        settings.Address is { } address
        ? new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = address,
            Name = settings.Name,
            ConnectionTimeout = settings.TimeLimit,
            AdditionalHeaders = settings.Authorization is null ? null : new Dictionary<string, string>(StringComparer.Ordinal) { ["Authorization"] = settings.Authorization },
        })
        : new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = settings.Command[0],
            Arguments = [.. settings.Command.Skip(1)],
            Name = settings.Name,
            InheritEnvironmentVariables = false,
            EnvironmentVariables = settings.Environment.ToDictionary(static variable => variable.Key, static variable => (string?)variable.Value, StringComparer.Ordinal),
        });

    /// <summary>Returns the text of an answer. Content that is not text is left out and named.</summary>
    public static string TextOf(CallToolResult result)
    {
        var parts = result.Content.Select(static block => block is TextContentBlock text ? text.Text : $"[Content of the type {block.Type} is left out.]").ToList();
        if (parts.Count == 0 && result.StructuredContent is { } structured)
        {
            parts.Add($"{structured}");
        }

        return string.Join('\n', parts);
    }
}
