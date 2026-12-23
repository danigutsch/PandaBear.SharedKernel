using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Source-generated serialization of the Conversions API body, so sending needs no reflection and stays trimming- and NativeAOT-safe.</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(MetaRequest))]
internal sealed partial class MetaJsonContext : JsonSerializerContext;
