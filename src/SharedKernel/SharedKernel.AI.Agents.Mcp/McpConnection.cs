using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace SharedKernel.AI.Agents.Mcp;

/// <summary>A connection to one Model Context Protocol server. It lists the tools of the server; <see cref="McpTools.Select"/> decides which of them an agent gets.</summary>
public sealed class McpConnection : IAsyncDisposable
{
    private readonly McpClient _client;
    private readonly McpServerSettings _settings;

    private McpConnection(McpClient client, McpServerSettings settings)
    {
        _client = client;
        _settings = settings;
    }

    /// <summary>Starts a local server or connects to a remote one.</summary>
    /// <param name="settings">How to reach the server.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>The connection. Disposing it stops a local server.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The settings have a problem. The message says which.</exception>
    /// <exception cref="McpConnectionException">The server did not start or did not answer as a Model Context Protocol server.</exception>
    public static async Task<McpConnection> Open(McpServerSettings settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Problem() is { } problem)
        {
            throw new ArgumentException(problem, nameof(settings));
        }

        IClientTransport transport = settings.Address is { } address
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
        return await Open(settings, transport, ct).ConfigureAwait(false);
    }

    /// <summary>Connects through a transport that the caller made.</summary>
    /// <exception cref="McpConnectionException">The server did not start or did not answer as a Model Context Protocol server.</exception>
    internal static async Task<McpConnection> Open(McpServerSettings settings, IClientTransport transport, CancellationToken ct)
    {
        try
        {
            var client = await McpClient.CreateAsync(transport, new McpClientOptions { InitializationTimeout = settings.TimeLimit }, cancellationToken: ct).ConfigureAwait(false);
            return new McpConnection(client, settings);
        }
        catch (Exception exception) when (IsFromServer(exception, ct))
        {
            // WHY: the message of the server is left out of ours: it is text from outside, and could repeat a credential.
            throw new McpConnectionException($"The server {settings} did not start or did not answer as a Model Context Protocol server ({exception.GetType().Name}).", exception);
        }
    }

    /// <summary>Lists the tools that the server offers now. A server can change them at any time, so list them for every agent session.</summary>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>The tools. None of them is granted yet.</returns>
    /// <exception cref="McpConnectionException">The server did not answer in the time limit of its settings.</exception>
    public async Task<IReadOnlyList<McpTool>> ListTools(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_settings.TimeLimit);
        try
        {
            var tools = await _client.ListToolsAsync(cancellationToken: limit.Token).ConfigureAwait(false);
            return [.. tools.Select(tool => new McpTool(_settings.Name, tool.Name, tool.Description, tool.JsonSchema, async (arguments, token) => await Call(tool.Name, arguments, token).ConfigureAwait(false)))];
        }
        catch (Exception exception) when (IsFromServer(exception, ct))
        {
            throw new McpConnectionException($"The server {_settings} did not list its tools ({exception.GetType().Name}).", exception);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _client.DisposeAsync().ConfigureAwait(false);

    private async ValueTask<McpToolAnswer> Call(string tool, AIFunctionArguments arguments, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_settings.TimeLimit);
        try
        {
            var result = await _client.CallToolAsync(tool, arguments.ToDictionary(StringComparer.Ordinal), cancellationToken: limit.Token).ConfigureAwait(false);
            return new McpToolAnswer(TextOf(result), result.IsError is true);
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            throw new AgentToolException($"The tool {tool} of the server {_settings.Name} did not answer in {_settings.TimeLimit.TotalSeconds:0} seconds.", exception);
        }
        catch (Exception exception) when (IsFromServer(exception, ct))
        {
            throw new AgentToolException($"The tool {tool} of the server {_settings.Name} could not be called ({exception.GetType().Name}).", exception);
        }
    }

    private static string TextOf(CallToolResult result)
    {
        var parts = result.Content.Select(static block => block is TextContentBlock text ? text.Text : $"[Content of the type {block.Type} is left out.]").ToList();
        if (parts.Count == 0 && result.StructuredContent is { } structured)
        {
            parts.Add($"{structured}");
        }

        return string.Join('\n', parts);
    }

    private static bool IsFromServer(Exception exception, CancellationToken ct) =>
        !ct.IsCancellationRequested && exception is McpException or IOException or HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException or System.ComponentModel.Win32Exception;
}
