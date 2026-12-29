using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents.Mcp;

/// <summary>Turns settings into a transport of the protocol, and an answer of the protocol into text.</summary>
internal static class McpWire
{
    /// <summary>Creates the transport to a server: its standard streams for a command or a container, HTTP for an address.</summary>
    /// <param name="settings">How to reach the server.</param>
    /// <param name="proxy">The proxy for the hosts of its container, or <see langword="null"/>.</param>
    public static IClientTransport TransportTo(McpServerSettings settings, HostListProxy? proxy = null) =>
        settings.Address is { } address
        ? new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = address,
            Name = settings.Name,
            ConnectionTimeout = settings.TimeLimit,
            AdditionalHeaders = settings.Authorization is null ? null : new Dictionary<string, string>(StringComparer.Ordinal) { ["Authorization"] = settings.Authorization },
        })
        : new StdioClientTransport(ProcessOf(settings, proxy));

    /// <summary>Returns the process of a local server: its command, or the program that runs its container.</summary>
    /// <param name="settings">How to reach the server.</param>
    /// <param name="proxy">The proxy for the hosts of its container, or <see langword="null"/>.</param>
    public static StdioClientTransportOptions ProcessOf(McpServerSettings settings, HostListProxy? proxy) => new()
    {
        Command = settings.Container is null ? settings.Command[0] : McpContainer.Program,
        Arguments = settings.Container is { } container ? [.. container.Arguments(proxy)] : [.. settings.Command.Skip(1)],
        Name = settings.Name,
        InheritEnvironmentVariables = false,


        // WHY: Nothing of this process is inherited, so a server sees no secret of it. The container program is not the server: it needs
        // to find its own helpers and storage, and the container gets only the variables named in its arguments.
        EnvironmentVariables = (settings.Container is null ? settings.Environment : PodmanEnvironment.OfThisProcess().Concat(settings.Environment))
            .GroupBy(static variable => variable.Key, StringComparer.Ordinal)
            .ToDictionary(static variable => variable.Key, static variable => (string?)variable.Last().Value, StringComparer.Ordinal),
    };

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
