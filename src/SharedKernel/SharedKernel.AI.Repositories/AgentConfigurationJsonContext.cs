using System.Text.Json.Serialization;

namespace SharedKernel.AI.Repositories;

/// <summary>Source-generated metadata for <c>.config/sharedkernel-agents.json</c>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(AgentConfiguration))]
internal sealed partial class AgentConfigurationJsonContext : JsonSerializerContext;
