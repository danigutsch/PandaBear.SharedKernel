using System.Text.Json.Serialization;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The source-generated metadata of <see cref="TokenSettings"/>, which refuses unknown, repeated, missing and null members.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(TokenSettings))]
internal sealed partial class TokenSettingsJsonContext : JsonSerializerContext;
