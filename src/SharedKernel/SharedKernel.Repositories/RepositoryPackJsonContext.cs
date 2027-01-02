using System.Text.Json.Serialization;

namespace SharedKernel.Repositories;

/// <summary>Source-generated metadata for <c>repo-pack.json</c>, as strict as <see cref="ConsumerConfigurationJsonContext"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(RepositoryPackManifest))]
internal sealed partial class RepositoryPackJsonContext : JsonSerializerContext;
