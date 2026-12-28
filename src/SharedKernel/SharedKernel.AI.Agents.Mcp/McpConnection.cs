using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents.Mcp;

/// <summary>A connection to one Model Context Protocol server. It lists the tools of the server; <see cref="McpTools.Select"/> decides which of them an agent gets.</summary>
public sealed class McpConnection : IAsyncDisposable
{
    private readonly McpClient _client;
    private readonly McpServerSettings _settings;
    private readonly HostListProxy? _proxy;

    private McpConnection(McpClient client, McpServerSettings settings, HostListProxy? proxy)
    {
        _client = client;
        _settings = settings;
        _proxy = proxy;
    }

    /// <summary>Gets what the proxy of a container with a list of hosts refused so far, each target and reason once. Empty for every other server.</summary>
    public IReadOnlyList<SandboxDenial> Denials => _proxy?.Denials ?? [];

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

        var proxy = settings.Container is { Hosts.Count: > 0 } container ? HostListProxy.Start(container.Hosts) : null;
        try
        {
            return await Open(settings, McpWire.TransportTo(settings, proxy), ct, proxy).ConfigureAwait(false);
        }
        catch
        {
            // WHY: A server that did not start leaves no proxy behind.
            if (proxy is not null)
            {
                await proxy.DisposeAsync().ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>Connects through a transport that the caller made.</summary>
    /// <exception cref="McpConnectionException">The server did not start or did not answer as a Model Context Protocol server.</exception>
    internal static async Task<McpConnection> Open(McpServerSettings settings, IClientTransport transport, CancellationToken ct, HostListProxy? proxy = null)
    {
        try
        {
            var client = await McpClient.CreateAsync(transport, new McpClientOptions { InitializationTimeout = settings.TimeLimit }, cancellationToken: ct).ConfigureAwait(false);
            return new McpConnection(client, settings, proxy);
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
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _client.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            // WHY: After the server, so that the proxy ends when nothing can use it anymore.
            if (_proxy is not null)
            {
                await _proxy.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async ValueTask<McpToolAnswer> Call(string tool, AIFunctionArguments arguments, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_settings.TimeLimit);
        try
        {
            var result = await _client.CallToolAsync(tool, arguments.ToDictionary(StringComparer.Ordinal), cancellationToken: limit.Token).ConfigureAwait(false);
            return new McpToolAnswer(McpWire.TextOf(result), result.IsError is true);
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

    private static bool IsFromServer(Exception exception, CancellationToken ct) =>
        !ct.IsCancellationRequested && exception is McpException or IOException or HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException or System.ComponentModel.Win32Exception;
}
