using System.Text.Json.Serialization;

namespace SharedKernel.Secrets;

/// <summary>
/// Source-generated metadata for <c>.config/sharedkernel-secrets-registry.json</c>, as strict as
/// <see cref="SecretsConfigurationJsonContext"/>: a property that the format does not define fails reading.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(RegistryConfiguration))]
internal sealed partial class RegistryJsonContext : JsonSerializerContext;
