using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Models;

/// <summary>The <see cref="ModelFormat.OpenResponses"/> format. The provider is asked to store nothing, so every request holds the whole conversation.</summary>
internal sealed class OpenResponsesProtocol : IModelProtocol
{
    private const string OriginProperty = "origin";
    private const string ItemProperty = "item";

    /// <inheritdoc />
    public string Path => "responses";

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">The request holds something that the format cannot carry.</exception>
    public JsonObject Write(ModelCall call)
    {
        ChatParts.RefuseUnsupported(call.Options);
        var request = new JsonObject
        {
            ["model"] = call.Model,
            ["input"] = new JsonArray([.. call.Messages.SelectMany(message => message.Contents.Select(content => Item(call, message.Role, content)).OfType<JsonNode>())]),
            ["store"] = false,

            // WHY: a server that cuts off the start of a long conversation would drop the rules of the agent, so it has to refuse instead.
            ["truncation"] = "disabled",
            ["include"] = new JsonArray("reasoning.encrypted_content"),
        };
        AddOptions(request, call.Options);
        return request;
    }

    /// <inheritdoc />
    /// <exception cref="ModelRequestException">The answer reports a failure or does not follow the format.</exception>
    public ChatResponse Read(ModelCall call, JsonElement body)
    {
        if (body.Text("status") is not (null or "completed" or "incomplete") || body.Get("error").ValueKind is JsonValueKind.Object)
        {
            throw ModelFailure.InAnswer(body);
        }

        var contents = body.RequiredItems("output").SelectMany(item => Contents(call, item)).ToList();
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, contents))
        {
            ResponseId = body.Text("id"),
            ModelId = body.Text("model") ?? call.Model,
            CreatedAt = body.Time("created_at"),
            FinishReason = FinishReason(body, contents),
        };
        ChatParts.AddUsage(response, body.Get("usage"), "input", "output");
        return response;
    }

    private static void AddOptions(JsonObject request, ChatOptions? options)
    {
        if (!string.IsNullOrEmpty(options?.Instructions))
        {
            request["instructions"] = options.Instructions;
        }

        if (options?.MaxOutputTokens is { } limit)
        {
            request["max_output_tokens"] = limit;
        }

        ChatParts.AddSampling(request, options);
        if (ChatParts.Effort(options) is { } effort)
        {
            request["reasoning"] = new JsonObject { ["effort"] = effort };
        }

        if (ChatParts.Functions(options).Select(Tool).ToArray() is { Length: > 0 } tools)
        {
            request["tools"] = new JsonArray(tools);
        }

        if (ToolChoice(options?.ToolMode) is { } choice)
        {
            request["tool_choice"] = choice;
        }
    }

    private static JsonNode Tool(AIFunctionDeclaration tool) => new JsonObject
    {
        ["type"] = "function",
        ["name"] = tool.Name,
        ["description"] = tool.Description,
        ["parameters"] = JsonNode.Parse(tool.JsonSchema.GetRawText()),
        ["strict"] = false,
    };

    private static JsonNode? ToolChoice(ChatToolMode? mode) => mode switch
    {
        NoneChatToolMode => "none",
        RequiredChatToolMode { RequiredFunctionName: { } name } => new JsonObject { ["type"] = "function", ["name"] = name },
        RequiredChatToolMode => "required",
        _ => null,
    };

    private static JsonObject? Item(ModelCall call, ChatRole role, AIContent content) => content switch
    {
        TextReasoningContent reasoning => Reasoning(call, reasoning),
        TextContent text => Message(role, text.Text),
        ErrorContent error => Message(role, error.Message),
        FunctionCallContent function => new JsonObject
        {
            ["type"] = "function_call",
            ["call_id"] = function.CallId,
            ["name"] = function.Name,
            ["arguments"] = ChatParts.Arguments(function),
        },
        FunctionResultContent result => new JsonObject
        {
            ["type"] = "function_call_output",
            ["call_id"] = result.CallId,
            ["output"] = ChatParts.Result(result),
        },
        _ => throw ChatParts.Unsupported(content),
    };

    private static JsonObject Message(ChatRole role, string text) => new() { ["type"] = "message", ["role"] = role.Value, ["content"] = text };

    private static JsonObject? Reasoning(ModelCall call, TextReasoningContent reasoning)
    {
        if (reasoning is not { ProtectedData: not null, AdditionalProperties: { } properties }
            || !string.Equals(Text(properties, OriginProperty), call.Origin, StringComparison.Ordinal))
        {
            return null;
        }

        return new JsonObject
        {
            ["type"] = "reasoning",
            ["id"] = Text(properties, ItemProperty),
            ["summary"] = reasoning.Text.Length is 0 ? [] : new JsonArray(new JsonObject { ["type"] = "summary_text", ["text"] = reasoning.Text }),
            ["encrypted_content"] = reasoning.ProtectedData,
        };
    }

    // After a conversation was stored its texts come back as JSON.
    private static string? Text(AdditionalPropertiesDictionary properties, string name) => properties.GetValueOrDefault(name) switch
    {
        JsonElement { ValueKind: JsonValueKind.String } stored => stored.GetString(),
        var value => value as string,
    };

    private static IEnumerable<AIContent> Contents(ModelCall call, JsonElement item) => item.Text("type") switch
    {
        "message" => item.Items("content").Select(Part).OfType<AIContent>(),
        "function_call" => [ChatParts.Call(item.Text("call_id"), item)],
        "reasoning" =>
        [
            new TextReasoningContent(string.Concat(item.Items("summary").Concat(item.Items("content")).Select(part => part.Text("text"))))
            {
                ProtectedData = item.Text("encrypted_content"),
                AdditionalProperties = new AdditionalPropertiesDictionary { [OriginProperty] = call.Origin, [ItemProperty] = item.Text("id") },
            },
        ],
        _ => [],
    };

    private static AIContent? Part(JsonElement part) => part.Text("type") switch
    {
        "output_text" => new TextContent(part.Text("text")),
        "refusal" => new ErrorContent(part.Text("refusal")),
        _ => null,
    };

    private static ChatFinishReason FinishReason(JsonElement body, List<AIContent> contents)
        => body.Get("incomplete_details").Text("reason") switch
        {
            "content_filter" => ChatFinishReason.ContentFilter,
            not null => ChatFinishReason.Length,
            null when body.Text("status") is "incomplete" => ChatFinishReason.Length,
            null when contents.Exists(content => content is FunctionCallContent) => ChatFinishReason.ToolCalls,
            null when contents.Exists(content => content is ErrorContent) => ChatFinishReason.ContentFilter,
            null => ChatFinishReason.Stop,
        };
}
