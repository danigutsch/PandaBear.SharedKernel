namespace SharedKernel.Android;

/// <summary>An app export that arrives in a directory, for example through file synchronization, and is kept encrypted.</summary>
/// <param name="Name">The name that a command selects the capture with: lowercase letters, digits and <c>-</c>.</param>
/// <param name="Directory">The directory with the exports, relative to the home directory.</param>
/// <param name="Pattern">The file name with <c>*</c> and <c>?</c> as wildcards. The newest match counts.</param>
/// <param name="Document">The encrypted document that the capture replaces, relative to the root of the encrypted files.</param>
/// <param name="OmitMembers">Members of the root object that are left out, such as accounts.</param>
/// <param name="ExactRecipients">The number of recipients that the rule of the document must have, or <see langword="null"/>.</param>
/// <param name="SameAudienceDocuments">Encrypted files whose recipients must equal those of the document.</param>
public sealed record CaptureSettings(
    string Name,
    string Directory,
    string Pattern,
    string Document,
    IReadOnlyList<string>? OmitMembers = null,
    int? ExactRecipients = null,
    IReadOnlyList<string>? SameAudienceDocuments = null)
{
    /// <summary>Gets the first problem, which starts with a property name, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !FileNames.IsSlug(Name) => "name must hold 1 to 64 lowercase letters, digits or '-'.",
        _ when !IO.RepositoryPath.IsValid(Directory) => "directory must be a path relative to the home directory with '/' separators.",
        _ when string.IsNullOrWhiteSpace(Pattern) || Pattern.AsSpan().ContainsAny('/', '\\') || Pattern.Any(char.IsControl) => "pattern must be a file name.",
        _ when OmitMembers?.Any(static member => member is null) == true => "omitMembers must hold member names.",
        _ => DocumentSettings.Problem(Document, "document") ?? DocumentSettings.AudienceProblem(ExactRecipients, SameAudienceDocuments),
    };
}
