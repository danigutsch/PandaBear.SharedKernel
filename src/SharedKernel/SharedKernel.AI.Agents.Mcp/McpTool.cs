using System.Text.Json;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents.Mcp;

/// <summary>A tool of a Model Context Protocol server, as an agent sees it. Its name starts with the name of the server, and its answers are marked as text from outside.</summary>
public sealed class McpTool : AIFunction
{
    /// <summary>What stands between the name of the server and the name of the tool.</summary>
    public const string Separator = "__";

    /// <summary>How long the name can be that a model sees. Longer names are refused by model providers.</summary>
    public const int MaxName = 64;

    /// <summary>How many characters of an answer the model gets.</summary>
    public const int MaxResult = 16_000;

    private readonly Func<AIFunctionArguments, CancellationToken, ValueTask<McpToolAnswer>> _call;

    /// <summary>Creates a tool.</summary>
    /// <param name="server">The name that the host gave the server.</param>
    /// <param name="toolName">The name that the server gave the tool.</param>
    /// <param name="description">What the server says about the tool. A model reads it.</param>
    /// <param name="schema">The schema of the arguments.</param>
    /// <param name="call">Calls the tool on the server.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public McpTool(string server, string toolName, string description, JsonElement schema, Func<AIFunctionArguments, CancellationToken, ValueTask<McpToolAnswer>> call)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(toolName);
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(call);
        Server = server;
        ToolName = toolName;
        Description = description;
        JsonSchema = schema.Clone();
        Fingerprint = McpToolFingerprint.Of(toolName, description, schema);
        _call = call;
    }

    /// <summary>Gets the name that the host gave the server.</summary>
    public string Server { get; }

    /// <summary>Gets the name that the server gave the tool.</summary>
    public string ToolName { get; }

    /// <summary>Gets what the tool looks like to a model now, to compare with the value from when it was granted.</summary>
    public string Fingerprint { get; }

    /// <inheritdoc />
    public override string Name => Server + Separator + ToolName;

    /// <inheritdoc />
    public override string Description { get; }

    /// <inheritdoc />
    public override JsonElement JsonSchema { get; }

    /// <summary>Gets a value indicating whether a model can call the tool by its name: letters, digits, <c>_</c> and <c>-</c>, and at most <see cref="MaxName"/> characters.</summary>
    public bool HasUsableName => Name.Length <= MaxName && ToolName.Length > 0 && Name.All(static character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    /// <inheritdoc />
    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var answer = await _call(arguments, cancellationToken).ConfigureAwait(false);
        return McpText.Mark(this, answer);
    }
}
