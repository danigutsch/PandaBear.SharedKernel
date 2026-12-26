using System.Text.Json.Serialization;

namespace SharedKernel.Workstation;

/// <summary>Source-generated metadata for the connections of Podman. A property that this library does not use is ignored; a missing required one fails.</summary>
[JsonSourceGenerationOptions(RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(EngineConnection[]))]
internal sealed partial class EngineConnectionJsonContext : JsonSerializerContext;
