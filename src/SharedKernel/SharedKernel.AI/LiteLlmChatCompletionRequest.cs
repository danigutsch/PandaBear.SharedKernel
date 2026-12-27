using System.Text.Json.Serialization;

namespace SharedKernel.AI;

/// <summary>Chat completion request body sent to the LiteLLM proxy.</summary>
/// <param name="Model">Name of the model the proxy routes the request to.</param>
/// <param name="Messages">Conversation messages that make up the prompt.</param>
/// <param name="ResponseFormat">Structured-output format the model response must follow.</param>
internal sealed record LiteLlmChatCompletionRequest(
    string Model,
    IReadOnlyList<LiteLlmMessage> Messages,
    [property: JsonPropertyName("response_format")] LiteLlmResponseFormat ResponseFormat);
