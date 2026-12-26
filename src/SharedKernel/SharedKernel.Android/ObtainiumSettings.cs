namespace SharedKernel.Android;

/// <summary>Where the Obtainium app keeps its data, and the encrypted documents of a repository that belong to it.</summary>
/// <param name="Package">The Android package of the app.</param>
/// <param name="MirrorDirectory">The directory on the phone in which the app keeps one JSON file per tracked app.</param>
/// <param name="ImportFile">The file on the phone that receives an import.</param>
/// <param name="LinkLimit">The longest <c>obtainium://</c> link, in characters.</param>
/// <param name="SnapshotSchemaVersion">The <c>schemaVersion</c> of a captured export.</param>
/// <param name="DeclarationDocument">The encrypted app declaration, relative to the root of the encrypted files.</param>
/// <param name="ExportDocument">The encrypted export, relative to the root of the encrypted files. A capture replaces it.</param>
/// <param name="ExactRecipients">The number of recipients that the rules of both documents must have, or <see langword="null"/>.</param>
/// <param name="SameAudienceDocuments">Encrypted files whose recipients must equal those of the export.</param>
public sealed record ObtainiumSettings(
    string Package = "dev.imranr.obtainium",
    string MirrorDirectory = "/sdcard/Android/data/dev.imranr.obtainium/files/app_data",
    string ImportFile = "/sdcard/Download/obtainium-import.json",
    int LinkLimit = 30000,
    int SnapshotSchemaVersion = 2,
    string? DeclarationDocument = null,
    string? ExportDocument = null,
    int? ExactRecipients = null,
    IReadOnlyList<string>? SameAudienceDocuments = null)
{
    /// <summary>The longest link limit that can be set.</summary>
    public const int MaxLinkLimit = 120 * 1024;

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
