using System.Text.Json.Serialization;

namespace SharedKernel.Secrets;

/// <summary>Source-generated metadata for <c>.config/sharedkernel-vault.json</c>, as strict as <see cref="SecretsConfigurationJsonContext"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(VaultConfiguration))]
internal sealed partial class VaultConfigurationJsonContext : JsonSerializerContext;
