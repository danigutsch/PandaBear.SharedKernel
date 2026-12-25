using System.Text.Json.Serialization;

namespace SharedKernel.Packages;

/// <summary>
/// Source-generated metadata for <c>.config/sharedkernel-externals.json</c>, as strict as
/// <see cref="PackagesConfigurationJsonContext"/>.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(ExternalsConfigurationDocument))]
internal sealed partial class ExternalsConfigurationJsonContext : JsonSerializerContext;
