using System.Text.Json.Serialization;

namespace SharedKernel.AI;

/// <summary>Structured-output format requested from the model.</summary>
/// <param name="Type">Response format kind, such as json_schema.</param>
/// <param name="JsonSchema">Schema definition the response must satisfy.</param>
internal sealed record LiteLlmResponseFormat(
    string Type,
    [property: JsonPropertyName("json_schema")] LiteLlmJsonSchema JsonSchema);
