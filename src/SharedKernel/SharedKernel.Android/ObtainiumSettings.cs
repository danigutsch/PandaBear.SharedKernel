using System.Text.Json.Serialization;

namespace SharedKernel.Android;

/// <summary>
/// Where the Obtainium app keeps its data, and the encrypted documents of a repository that belong to it. <see cref="PhoneConfiguration"/> creates only
/// valid settings.
/// </summary>
public sealed record ObtainiumSettings
{
    private const int MaxLinkLimit = 120 * 1024;

    /// <summary>Creates settings that <see cref="Problem"/> judges.</summary>
    [JsonConstructor]
    internal ObtainiumSettings()
    {
    }

    /// <summary>Gets the Android package of the app.</summary>
    [JsonInclude]
    public string Package { get; internal init; } = "dev.imranr.obtainium";

    /// <summary>Gets the directory on the phone in which the app keeps one JSON file per tracked app.</summary>
    [JsonInclude]
    public string MirrorDirectory { get; internal init; } = "/sdcard/Android/data/dev.imranr.obtainium/files/app_data";

    /// <summary>Gets the file on the phone that receives an import.</summary>
    [JsonInclude]
    public string ImportFile { get; internal init; } = "/sdcard/Download/obtainium-import.json";

    /// <summary>Gets the longest <c>obtainium://</c> link, in characters.</summary>
    [JsonInclude]
    public int LinkLimit { get; internal init; } = 30000;

    /// <summary>Gets the <c>schemaVersion</c> of a captured export.</summary>
    [JsonInclude]
    public int SnapshotSchemaVersion { get; internal init; } = 2;

    /// <summary>Gets the encrypted app declaration, relative to the root of the encrypted files.</summary>
    [JsonInclude]
    public string? DeclarationDocument { get; internal init; }

    /// <summary>Gets the encrypted export, relative to the root of the encrypted files. A capture replaces it.</summary>
    [JsonInclude]
    public string? ExportDocument { get; internal init; }

    /// <summary>Gets the number of recipients that the rules of both documents must have, or <see langword="null"/>.</summary>
    [JsonInclude]
    public int? ExactRecipients { get; internal init; }

    /// <summary>Gets the encrypted files whose recipients must equal those of the export.</summary>
    [JsonInclude]
    public IReadOnlyList<string>? SameAudienceDocuments { get; internal init; }

    /// <summary>Gets the first problem, which starts with a property name, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !AndroidNames.IsPackage(Package) => "package must be an Android package name.",
        _ when !AndroidNames.IsDevicePath(MirrorDirectory) => "mirrorDirectory must be an absolute path on the phone, at least two levels deep.",
        _ when !AndroidNames.IsDevicePath(ImportFile) => "importFile must be an absolute path on the phone, at least two levels deep.",
        { LinkLimit: < 100 or > MaxLinkLimit } => "linkLimit must be from 100 to 122880.",
        { SnapshotSchemaVersion: < 1 } => "snapshotSchemaVersion must be positive.",
        _ => DocumentSettings.Problem(DeclarationDocument, "declarationDocument")
            ?? DocumentSettings.Problem(ExportDocument, "exportDocument")
            ?? DocumentSettings.AudienceProblem(ExactRecipients, SameAudienceDocuments),
    };
}
