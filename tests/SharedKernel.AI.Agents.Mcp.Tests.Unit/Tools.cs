using System.Text.Json;

namespace SharedKernel.AI.Agents.Mcp.Tests.Unit;

/// <summary>Creates tools the way a server offers them.</summary>
internal static class Tools
{
    /// <summary>A schema with one text argument.</summary>
    public const string Schema = """{"type":"object","properties":{"query":{"type":"string"}},"required":["query"]}""";

    /// <summary>Creates a tool of the server <c>docs</c> that answers with a fixed text.</summary>
    public static McpTool Create(string name, string description = "Searches the documentation.", string schema = Schema, string answer = "Found.", bool isError = false) =>
        new("docs", name, description, Parse(schema), (_, _) => ValueTask.FromResult(new McpToolAnswer(answer, isError)));

    /// <summary>Grants a tool as it looks now.</summary>
    public static McpToolGrant Grant(McpTool tool, bool writes = false) => new(tool.ToolName, tool.Fingerprint) { Writes = writes };

    /// <summary>Reads JSON.</summary>
    public static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
