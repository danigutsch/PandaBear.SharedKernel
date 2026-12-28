namespace SharedKernel.AI.Agents.Mcp;

/// <summary>Decides which tools of a server an agent gets. A server is not trusted as a whole: only a tool that a person granted exists for an agent, and only as long as it looks the same.</summary>
public static class McpTools
{
    /// <summary>Compares what a server offers with what was granted.</summary>
    /// <param name="tools">The tools that the server offers now.</param>
    /// <param name="grants">The tools that a person granted for this agent.</param>
    /// <param name="readOnly">Whether the agent may only read, as one that reviews. It then gets no tool that a grant marks as writing.</param>
    /// <returns>The tools for the agent, and the decision about every tool.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A tool is granted twice.</exception>
    public static McpToolSelection Select(IEnumerable<McpTool> tools, IEnumerable<McpToolGrant> grants, bool readOnly)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(grants);
        var granted = new Dictionary<string, McpToolGrant>(StringComparer.Ordinal);
        foreach (var grant in grants)
        {
            if (!granted.TryAdd(grant.ToolName, grant))
            {
                throw new ArgumentException($"The tool {grant.ToolName} is granted twice.", nameof(grants));
            }
        }

        McpToolStatus[] all = [.. tools.Select(tool => new McpToolStatus(tool, StateOf(tool, granted.GetValueOrDefault(tool.ToolName), readOnly)))];
        var offered = all.Where(static status => status.State is McpToolState.Offered).Select(static status => status.Tool);
        var known = all.Select(static status => status.Tool.ToolName).ToHashSet(StringComparer.Ordinal);
        return new McpToolSelection([.. offered], all, [.. granted.Keys.Where(name => !known.Contains(name)).Order(StringComparer.Ordinal)]);
    }

    private static McpToolState StateOf(McpTool tool, McpToolGrant? grant, bool readOnly) => grant switch
    {
        null => McpToolState.NotGranted,
        _ when !string.Equals(grant.Fingerprint, tool.Fingerprint, StringComparison.Ordinal) => McpToolState.Changed,
        _ when !tool.HasUsableName => McpToolState.UnusableName,
        { Writes: true } when readOnly => McpToolState.Writes,
        _ => McpToolState.Offered,
    };
}
