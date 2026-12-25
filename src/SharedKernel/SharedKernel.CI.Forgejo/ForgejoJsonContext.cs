using System.Text.Json.Serialization;

namespace SharedKernel.CI.Forgejo;

/// <summary>
/// Source-generated JSON metadata for the Forgejo releases and commit status APIs. The properties that the provider reads are required and
/// may not be null; the API's other properties are ignored.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(ForgejoRelease[]))]
[JsonSerializable(typeof(ForgejoTaggedRelease))]
[JsonSerializable(typeof(ForgejoCombinedStatus))]
internal sealed partial class ForgejoJsonContext : JsonSerializerContext;
