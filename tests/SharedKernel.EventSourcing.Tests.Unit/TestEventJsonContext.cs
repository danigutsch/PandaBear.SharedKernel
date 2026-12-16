using System.Text.Json.Serialization;

namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Source-generated JSON metadata for the test events.</summary>
[JsonSerializable(typeof(NameChanged))]
[JsonSerializable(typeof(TourPublished))]
internal sealed partial class TestEventJsonContext : JsonSerializerContext;
