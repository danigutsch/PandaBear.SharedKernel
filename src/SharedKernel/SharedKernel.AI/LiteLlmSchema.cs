namespace SharedKernel.AI;

/// <summary>Object schema describing the expected response fields.</summary>
/// <param name="Type">JSON schema type of the root value, normally object.</param>
/// <param name="Properties">Schema of each expected field keyed by field name.</param>
/// <param name="Required">Names of fields the response must contain.</param>
/// <param name="AdditionalProperties">Whether fields not listed in the schema are allowed.</param>
internal sealed record LiteLlmSchema(
    string Type,
    IReadOnlyDictionary<string, LiteLlmSchemaProperty> Properties,
    IReadOnlyList<string> Required,
    bool AdditionalProperties);
