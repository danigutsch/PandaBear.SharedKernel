using System.Text.Json.Serialization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Source-generated serialization of the Measurement Protocol body, so sending needs no reflection and stays trimming- and NativeAOT-safe.</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Ga4Request))]
internal sealed partial class Ga4JsonContext : JsonSerializerContext;
