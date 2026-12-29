using System.Text.Json.Serialization;

namespace SharedKernel.Workstation;

/// <summary>
/// Source-generated metadata for <c>.config/sharedkernel-workstation.json</c> and the documents with protected data. Property names are camelCase and match exactly. A
/// property that the format does not define, a property given twice in one object, a missing required property, a
/// <see langword="null"/> where a value is required, a comment, and a trailing comma fail reading.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(WorkstationDocument))]
[JsonSerializable(typeof(SshHostsDocument))]
[JsonSerializable(typeof(InboundKeysDocument))]
[JsonSerializable(typeof(NotificationRecipientDocument))]
[JsonSerializable(typeof(PrivateReceipt))]
[JsonSerializable(typeof(GitCredentialsReceipt))]
[JsonSerializable(typeof(PowerShellSyntax))]
[JsonSerializable(typeof(JsonSettingsDocument))]
[JsonSerializable(typeof(RepositorySearch))]
internal sealed partial class WorkstationJsonContext : JsonSerializerContext;
