using System.Text.Json.Serialization;

namespace SharedKernel.Forge;

/// <summary>Source-generated JSON metadata for <c>.config/sharedkernel-forge.json</c>: every property is required, and an unknown or repeated one is an error.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(TrainPolicyDocument))]
internal sealed partial class TrainPolicyJsonContext : JsonSerializerContext;
