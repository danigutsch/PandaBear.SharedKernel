namespace SharedKernel.AI;

/// <summary>Named JSON schema used to constrain model output.</summary>
/// <param name="Name">Identifier of the schema.</param>
/// <param name="Schema">Schema body describing the expected object.</param>
/// <param name="Strict">Whether the model must follow the schema exactly.</param>
internal sealed record LiteLlmJsonSchema(string Name, LiteLlmSchema Schema, bool Strict);
