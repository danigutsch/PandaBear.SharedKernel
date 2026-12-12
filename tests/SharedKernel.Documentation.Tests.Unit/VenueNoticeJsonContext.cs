using System.Text.Json.Serialization;

namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>The source-generated venue event serializer.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(VenueOpeningNotice))]
[JsonSerializable(typeof(VenueClosingNotice))]
internal sealed partial class VenueNoticeJsonContext : JsonSerializerContext;
