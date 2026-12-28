namespace SharedKernel.AI.Agents.Mcp;

/// <summary>One tool of a server and what was decided about it.</summary>
/// <param name="Tool">The tool as the server offers it now.</param>
/// <param name="State">Whether an agent gets it.</param>
public sealed record McpToolStatus(McpTool Tool, McpToolState State);
