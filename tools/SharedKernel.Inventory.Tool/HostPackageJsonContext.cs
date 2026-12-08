using System.Text.Json.Serialization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Strict source-generated JSON for a site operator's apt lock.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(HostPackageLock))]
internal sealed partial class HostPackageJsonContext : JsonSerializerContext;
