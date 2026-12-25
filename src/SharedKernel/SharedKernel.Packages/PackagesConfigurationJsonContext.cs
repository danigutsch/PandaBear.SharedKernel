using System.Text.Json.Serialization;

namespace SharedKernel.Packages;

/// <summary>
/// Source-generated metadata for <c>.config/sharedkernel-packages.json</c>. Property names are camelCase and match
/// exactly. A property that the format does not define, a property given twice in one object, a missing required
/// property, a <see langword="null"/> where a value is required, a comment, and a trailing comma fail reading. An absent optional section is not written.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(PackagesConfigurationDocument))]
internal sealed partial class PackagesConfigurationJsonContext : JsonSerializerContext;
