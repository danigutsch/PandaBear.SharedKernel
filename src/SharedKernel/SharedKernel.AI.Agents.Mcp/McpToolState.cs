namespace SharedKernel.AI.Agents.Mcp;

/// <summary>Whether an agent gets a tool of a server, and why not.</summary>
public enum McpToolState
{
    /// <summary>The agent gets the tool.</summary>
    Offered,

    /// <summary>Nobody granted the tool, so it does not exist for the agent.</summary>
    NotGranted,

    /// <summary>The server changed the name, the description or the arguments since the grant. The tool is off until a person grants it again.</summary>
    Changed,

    /// <summary>The tool changes something, and the agent may only read.</summary>
    Writes,

    /// <summary>A model cannot call the tool by its name.</summary>
    UnusableName,
}
