namespace SharedKernel.AI.Models;

/// <summary>The format in which a provider takes requests.</summary>
public enum ModelFormat
{
    /// <summary>The vendor-neutral Open Responses specification, at <c>responses</c>.</summary>
    OpenResponses,

    /// <summary>The older chat completions format, at <c>chat/completions</c>.</summary>
    ChatCompletions,
}
