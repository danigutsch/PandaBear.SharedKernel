using System.Text.Json.Serialization;

namespace SharedKernel.Repositories;

/// <summary>Serializes the record of an extraction.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n", RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(RepositoryProvenance))]
internal sealed partial class RepositoryProvenanceJsonContext : JsonSerializerContext;
