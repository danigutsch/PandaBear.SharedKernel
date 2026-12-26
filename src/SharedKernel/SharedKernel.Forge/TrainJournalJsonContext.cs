using System.Text.Json.Serialization;

namespace SharedKernel.Forge;

/// <summary>Source-generated JSON metadata for the files that a train keeps beside its lock.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TrainRound))]
[JsonSerializable(typeof(TrainEnd))]
internal sealed partial class TrainJournalJsonContext : JsonSerializerContext;
