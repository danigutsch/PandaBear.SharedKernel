using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Models;

/// <summary>Translates the parts that both formats share.</summary>
internal static class ChatParts
{
    // The default options indent, and every space costs tokens.
    private static readonly JsonSerializerOptions Compact = new(AIJsonUtilities.DefaultOptions) { WriteIndented = false };

    /// <summary>Refuses options that neither format carries, so that nothing is dropped without notice.</summary>
    /// <exception cref="NotSupportedException">An option cannot be sent.</exception>
    public static void RefuseUnsupported(ChatOptions? options)
    {
        var name = options switch
        {
            { ConversationId: not null } => nameof(ChatOptions.ConversationId),
            { StopSequences.Count: > 0 } => nameof(ChatOptions.StopSequences),
            { TopK: not null } => nameof(ChatOptions.TopK),
            { Seed: not null } => nameof(ChatOptions.Seed),
            { FrequencyPenalty: not null } => nameof(ChatOptions.FrequencyPenalty),
            { PresencePenalty: not null } => nameof(ChatOptions.PresencePenalty),
            { ResponseFormat: not null and not ChatResponseFormatText } => nameof(ChatOptions.ResponseFormat),
            _ => UnsupportedByRouter(options),
        };

        if (name is not null)
        {
            throw new NotSupportedException($"The option '{name}' cannot be sent to the model.");
        }
    }

    private static string? UnsupportedByRouter(ChatOptions? options) => options switch
    {
        { AllowBackgroundResponses: true } => nameof(ChatOptions.AllowBackgroundResponses),
        { ContinuationToken: not null } => nameof(ChatOptions.ContinuationToken),
        { ModelId: not null } => nameof(ChatOptions.ModelId),
        { AdditionalProperties.Count: > 0 } => nameof(ChatOptions.AdditionalProperties),
        { RawRepresentationFactory: not null } => nameof(ChatOptions.RawRepresentationFactory),
        { Reasoning.Output: not null } => nameof(ReasoningOptions.Output),
        _ => null,
    };

    /// <summary>Creates the failure for content that the format cannot carry.</summary>
    public static NotSupportedException Unsupported(object part) => new($"'{part.GetType().Name}' cannot be sent to the model.");

    /// <summary>Gets the tools of a request.</summary>
    /// <exception cref="NotSupportedException">A tool is not a function.</exception>
    public static IEnumerable<AIFunctionDeclaration> Functions(ChatOptions? options)
        => (options?.Tools ?? []).Select(tool => tool as AIFunctionDeclaration ?? throw Unsupported(tool));

    /// <summary>Adds the limits that have the same name in both formats.</summary>
    public static void AddSampling(JsonObject request, ChatOptions? options)
    {
        if (options?.Temperature is { } temperature)
        {
            request["temperature"] = temperature;
        }

        if (options?.TopP is { } topP)
        {
            request["top_p"] = topP;
        }

        if (options?.AllowMultipleToolCalls is { } isParallel)
        {
            request["parallel_tool_calls"] = isParallel;
        }
    }

    /// <summary>Gets the name of an effort, or <see langword="null"/> when none is set.</summary>
    public static string? Effort(ChatOptions? options) => options?.Reasoning?.Effort switch
    {
        ReasoningEffort.None => "none",
        ReasoningEffort.Low => "low",
        ReasoningEffort.Medium => "medium",
        ReasoningEffort.High => "high",
        ReasoningEffort.ExtraHigh => "xhigh",
        _ => null,
    };

    /// <summary>Writes the arguments of a call. Broken arguments are sent as an empty object, because providers refuse broken JSON.</summary>
    public static string Arguments(FunctionCallContent call)
        => JsonSerializer.Serialize(
            call.Arguments ?? new Dictionary<string, object?>(StringComparer.Ordinal), Compact.GetTypeInfo<IDictionary<string, object?>>());

    /// <summary>Writes the result of a call.</summary>
    public static string Result(FunctionResultContent result) => result.Result switch
    {
        null => string.Empty,
        string text => text,
        var value => JsonSerializer.Serialize(value, Compact.GetTypeInfo(value.GetType())),
    };

    /// <summary>Reads a call. Broken arguments end up in <see cref="FunctionCallContent.Exception"/>.</summary>
    /// <exception cref="ModelRequestException">The call has no identity or name, or its arguments are neither text nor an object.</exception>
    public static FunctionCallContent Call(string? id, JsonElement function) => FunctionCallContent.CreateFromParsedArguments(
        ArgumentText(function.Get("arguments")), id ?? throw JsonReading.Invalid(), function.RequiredText("name"), ParseArguments);

    /// <summary>Reads the token counts.</summary>
    public static void AddUsage(ChatResponse response, JsonElement usage, string inputName, string outputName)
    {
        if (usage.ValueKind is not JsonValueKind.Object)
        {
            return;
        }

        response.Usage = new UsageDetails
        {
            InputTokenCount = usage.Number($"{inputName}_tokens"),
            OutputTokenCount = usage.Number($"{outputName}_tokens"),
            TotalTokenCount = usage.Number("total_tokens"),
            CachedInputTokenCount = usage.Get($"{inputName}_tokens_details").Number("cached_tokens"),
            ReasoningTokenCount = usage.Get($"{outputName}_tokens_details").Number("reasoning_tokens"),
        };
    }

    private static string ArgumentText(JsonElement arguments) => arguments.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => string.Empty,
        JsonValueKind.String => arguments.GetString()!,

        // WHY: Some servers forget to write the arguments as text.
        JsonValueKind.Object => arguments.GetRawText(),
        _ => throw JsonReading.Invalid(),
    };

    private static Dictionary<string, object?> ParseArguments(string json)
    {
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (json.Length > 0)
        {
            foreach (var property in JsonElement.Parse(json).EnumerateObject())
            {
                arguments[property.Name] = property.Value;
            }
        }

        // WHY: Half a character only shows when the arguments are written, which would break every later request of the conversation.
        _ = JsonSerializer.Serialize(arguments, Compact.GetTypeInfo<IDictionary<string, object?>>());
        return arguments;
    }
}
