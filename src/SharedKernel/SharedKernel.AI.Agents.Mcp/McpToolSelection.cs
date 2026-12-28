namespace SharedKernel.AI.Agents.Mcp;

/// <summary>The tools of a server, split into those an agent gets and the rest.</summary>
/// <param name="Offered">The tools that the agent gets.</param>
/// <param name="All">Every tool that the server offers, with the decision about it.</param>
/// <param name="Missing">The names of granted tools that the server does not offer anymore.</param>
public sealed record McpToolSelection(IReadOnlyList<McpTool> Offered, IReadOnlyList<McpToolStatus> All, IReadOnlyList<string> Missing);
