using System.Text.Json.Serialization;

namespace SharedKernel.Android;

/// <summary>
/// Source-generated metadata for the configuration and the QR code list. Property names are camelCase and match exactly. A property that the format does
/// not define, a repeated or missing required property, a <see langword="null"/> where a value is required, a comment, and a trailing comma fail reading.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(PhoneDocument))]
[JsonSerializable(typeof(QrCodeListDocument))]
internal sealed partial class PhoneJsonContext : JsonSerializerContext;
