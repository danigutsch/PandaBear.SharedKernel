namespace SharedKernel.AI.Agents.Mcp;

/// <summary>The decision of a person that agents may use one tool of a server, as it looked at that moment.</summary>
/// <param name="ToolName">The name that the server gave the tool.</param>
/// <param name="Fingerprint">The value of <see cref="McpTool.Fingerprint"/> when the tool was granted.</param>
public sealed record McpToolGrant(string ToolName, string Fingerprint)
{
    /// <summary>Gets a value indicating whether the person says that the tool changes something. What the server says about that does not count.</summary>
    public bool Writes { get; init; }
}
