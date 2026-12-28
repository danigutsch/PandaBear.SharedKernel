namespace SharedKernel.AI.Agents.Mcp;

/// <summary>What a tool of a server answered.</summary>
/// <param name="Text">The text of the answer. It comes from outside.</param>
/// <param name="IsError">Whether the server says that the call failed.</param>
public sealed record McpToolAnswer(string Text, bool IsError);
