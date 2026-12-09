using System.Text.Json.Serialization;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Serializes named readings and their source timestamps for the operator.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(IReadOnlyDictionary<string, MetricSample?>), TypeInfoPropertyName = "Samples")]
internal sealed partial class MetricCommandJsonContext : JsonSerializerContext;
