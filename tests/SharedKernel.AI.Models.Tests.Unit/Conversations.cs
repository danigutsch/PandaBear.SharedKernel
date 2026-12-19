using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Conversations and options that the format tests share.</summary>
internal static class Conversations
{
    /// <summary>Gets a conversation in which a tool was called and answered.</summary>
    internal static IReadOnlyList<ChatMessage> WithToolResult =>
    [
        new(ChatRole.System, "Be brief."),
        new(ChatRole.User, "What does the file say?"),
        new(ChatRole.Assistant,
        [
            new TextContent("I will look."),
            new FunctionCallContent("call_1", "read_file", new Dictionary<string, object?>(StringComparer.Ordinal) { ["path"] = "README.md", ["lines"] = 20 }),
        ]),
        new(ChatRole.Tool, [new FunctionResultContent("call_1", "# Title")]),
    ];

    /// <summary>Gets options with one tool.</summary>
    internal static ChatOptions WithTool => new()
    {
        Instructions = "You read files.",
        MaxOutputTokens = 500,
        Temperature = 0.5f,
        Tools = [new ReadFileTool()],
    };

    /// <summary>Fails with both texts when they are not the same JSON.</summary>
    internal static void ShouldBeJson(this string? actual, string expected)
    {
        var actualNode = JsonNode.Parse(actual.ShouldNotBeNull());
        var expectedNode = JsonNode.Parse(expected);
        if (!JsonNode.DeepEquals(actualNode, expectedNode))
        {
            Assert.Fail($"Expected:\n{expectedNode?.ToJsonString()}\nActual:\n{actualNode?.ToJsonString()}");
        }
    }

    /// <summary>Reads one property of a request body.</summary>
    internal static string? Property(this CapturedHttpRequest? request, string name)
        => JsonNode.Parse(request.ShouldNotBeNull().Body.ShouldNotBeNull()).ShouldNotBeNull()[name]?.ToJsonString();

    private sealed class ReadFileTool : AIFunctionDeclaration
    {
        public override string Name => "read_file";

        public override string Description => "Reads a file.";

        public override JsonElement JsonSchema => JsonElement.Parse("""{"type":"object","properties":{"path":{"type":"string"}},"required":["path"]}""");
    }
}
