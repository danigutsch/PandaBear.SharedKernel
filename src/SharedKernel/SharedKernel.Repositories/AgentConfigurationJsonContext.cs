using System.Text.Json.Serialization;

namespace SharedKernel.Repositories;

/// <summary>Source-generated metadata for <c>.config/sharedkernel-agents.json</c>, as strict as <see cref="ConsumerConfigurationJsonContext"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(AgentConfiguration))]
internal sealed partial class AgentConfigurationJsonContext : JsonSerializerContext;
