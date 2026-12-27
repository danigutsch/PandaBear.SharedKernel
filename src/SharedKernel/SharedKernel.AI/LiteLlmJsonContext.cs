using System.Text.Json.Serialization;
using System.Text.Json;

namespace SharedKernel.AI;

/// <summary>Source-generated JSON serialization context for the LiteLLM request and response models, so serialization stays trim and AOT safe.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(LiteLlmChatCompletionRequest))]
[JsonSerializable(typeof(LiteLlmChatCompletionResponse))]
[JsonSerializable(typeof(GeneratedImageText))]
internal sealed partial class LiteLlmJsonContext : JsonSerializerContext;
