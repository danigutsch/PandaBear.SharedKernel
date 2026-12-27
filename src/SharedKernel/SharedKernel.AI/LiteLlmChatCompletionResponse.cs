using System.Text.Json;

namespace SharedKernel.AI;

/// <summary>Chat completion response returned by the LiteLLM proxy.</summary>
/// <param name="Choices">Completion candidates produced by the model.</param>
internal sealed record LiteLlmChatCompletionResponse(IReadOnlyList<LiteLlmChoice> Choices)
{
    /// <summary>Gets the provider's optional usage object.</summary>
    public JsonElement Usage { get; init; }
}
