using System.Text.Json.Serialization;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// Source-generated metadata for <c>.config/sharedkernel-backups.json</c>, the catalog and its private inventory, the fleet inventory, and the settings of the Windows
/// worker. Property names are camelCase and match exactly. A property that the format does not define, a repeated or missing required property, a <see langword="null"/> where a value is
/// required, a comment, and a trailing comma fail reading.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(BackupsDocument))]
[JsonSerializable(typeof(BackupCatalogDocument))]
[JsonSerializable(typeof(CatalogInventoryDocument))]
[JsonSerializable(typeof(FleetInventoryDocument))]
[JsonSerializable(typeof(WindowsJobDocument))]
[JsonSerializable(typeof(BackupReport))]
internal sealed partial class BackupsJsonContext : JsonSerializerContext;
