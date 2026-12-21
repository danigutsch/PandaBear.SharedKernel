using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Models;

/// <summary>The <see cref="ModelFormat.ChatCompletions"/> format. Reasoning is read but never sent back, because the format has no common way to do that.</summary>
internal sealed class ChatCompletionsProtocol : IModelProtocol
{
    /// <inheritdoc />
    public string Path => "chat/completions";

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">The request holds something that the format cannot carry.</exception>
    public JsonObject Write(ModelCall call)
    {
        ChatParts.RefuseUnsupported(call.Options);
        var messages = new JsonArray();
        if (!string.IsNullOrEmpty(call.Options?.Instructions))
        {
            messages.Add((JsonNode)Message(ChatRole.System, call.Options.Instructions));
        }

        foreach (var message in call.Messages.SelectMany(Messages))
        {
            messages.Add((JsonNode)message);
        }

        var request = new JsonObject { ["model"] = call.Model, ["messages"] = messages };
        AddOptions(request, call.Options);
        return request;
    }

    /// <inheritdoc />
    /// <exception cref="ModelRequestException">The answer reports a failure or does not follow the format.</exception>
    public ChatResponse Read(ModelCall call, JsonElement body)
    {
        if (body.Get("error").ValueKind is JsonValueKind.Object)
        {
            throw ModelFailure.InAnswer(body);
        }

        var choice = body.RequiredItems("choices").FirstOrDefault();
        if (choice.Text("finish_reason") is "error" or "network_error")
        {
            throw ModelFailure.InAnswer(choice);
        }

        var message = choice.Get("message");
        if (message.ValueKind is not JsonValueKind.Object)
        {
            throw JsonReading.Invalid();
        }

        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, [.. Contents(message)]))
        {
            ResponseId = body.Text("id"),
            ModelId = body.Text("model") ?? call.Model,
            CreatedAt = body.Time("created"),
            FinishReason = FinishReason(choice, message),
        };
        ChatParts.AddUsage(response, body.Get("usage"), "prompt", "completion");
        return response;
    }

    private static void AddOptions(JsonObject request, ChatOptions? options)
    {
        if (options?.MaxOutputTokens is { } limit)
        {
            request["max_tokens"] = limit;
        }

        ChatParts.AddSampling(request, options);
        if (ChatParts.Effort(options) is { } effort)
        {
            request["reasoning_effort"] = effort;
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
        ["function"] = new JsonObject
        {
            ["name"] = tool.Name,
            ["description"] = tool.Description,
            ["parameters"] = JsonNode.Parse(tool.JsonSchema.GetRawText()),
        },
    };

    private static JsonNode? ToolChoice(ChatToolMode? mode) => mode switch
    {
        NoneChatToolMode => "none",
        RequiredChatToolMode { RequiredFunctionName: { } name } => new JsonObject { ["type"] = "function", ["function"] = new JsonObject { ["name"] = name } },
        RequiredChatToolMode => "required",
        _ => null,
    };

    private static JsonObject Message(ChatRole role, string? text) => new() { ["role"] = role.Value, ["content"] = text };

    private static IEnumerable<JsonObject> Messages(ChatMessage message)
    {
        var texts = new List<string>();
        var calls = new JsonArray();
        foreach (var content in message.Contents)
        {
            switch (content)
            {
                case FunctionResultContent result:
                    yield return new JsonObject { ["role"] = "tool", ["tool_call_id"] = result.CallId, ["content"] = ChatParts.Result(result) };
                    break;
                case FunctionCallContent call:
                    calls.Add((JsonNode)Call(call));
                    break;
                case TextContent text:
                    texts.Add(text.Text);
                    break;
                case ErrorContent error:
                    texts.Add(error.Message);
                    break;
                case TextReasoningContent:
                    break;
                default:
                    throw ChatParts.Unsupported(content);
            }
        }

        if (texts.Count > 0 || calls.Count > 0)
        {
            var translated = Message(message.Role, texts.Count > 0 ? string.Join('\n', texts) : null);
            if (calls.Count > 0)
            {
                translated["tool_calls"] = calls;
            }

            yield return translated;
        }
    }

    private static JsonObject Call(FunctionCallContent call) => new()
    {
        ["id"] = call.CallId,
        ["type"] = "function",
        ["function"] = new JsonObject { ["name"] = call.Name, ["arguments"] = ChatParts.Arguments(call) },
    };

    private static IEnumerable<AIContent> Contents(JsonElement message)
    {
        if ((message.Text("reasoning_content") ?? message.Text("reasoning")) is { Length: > 0 } reasoning)
        {
            yield return new TextReasoningContent(reasoning);
        }

        if (message.Text("content") is { Length: > 0 } text)
        {
            yield return new TextContent(text);
        }

        if (message.Text("refusal") is { Length: > 0 } refusal)
        {
            yield return new ErrorContent(refusal);
        }

        foreach (var call in message.Items("tool_calls"))
        {
            yield return ChatParts.Call(call.Text("id"), call.Get("function"));
        }
    }

    private static ChatFinishReason FinishReason(JsonElement choice, JsonElement message) => choice.Text("finish_reason") switch
    {
        "length" or "model_context_window_exceeded" => ChatFinishReason.Length,
        "content_filter" or "sensitive" => ChatFinishReason.ContentFilter,
        _ when message.Items("tool_calls").Any() => ChatFinishReason.ToolCalls,
        _ when message.Text("refusal") is { Length: > 0 } => ChatFinishReason.ContentFilter,
        _ => ChatFinishReason.Stop,
    };
}
