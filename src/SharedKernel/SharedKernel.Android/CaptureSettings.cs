using System.Text.Json.Serialization;

namespace SharedKernel.Android;

/// <summary>
/// An app export that arrives in a directory, for example through file synchronization, and is kept encrypted. <see cref="PhoneConfiguration"/> creates
/// only valid settings.
/// </summary>
public sealed record CaptureSettings
{
    /// <summary>Creates settings that <see cref="Problem"/> judges.</summary>
    [JsonConstructor]
    internal CaptureSettings(
        string name,
        string directory,
        string pattern,
        string document,
        IReadOnlyList<string>? omitMembers = null,
        int? exactRecipients = null,
        IReadOnlyList<string>? sameAudienceDocuments = null)
    {
        Name = name;
        Directory = directory;
        Pattern = pattern;
        Document = document;
        OmitMembers = omitMembers;
        ExactRecipients = exactRecipients;
        SameAudienceDocuments = sameAudienceDocuments;
    }

    /// <summary>Gets the name that a command selects the capture with: lowercase letters, digits and <c>-</c>.</summary>
    public string Name { get; }

    /// <summary>Gets the directory with the exports, relative to the home directory.</summary>
    public string Directory { get; }

    /// <summary>Gets the file name with <c>*</c> and <c>?</c> as wildcards. The newest match counts.</summary>
    public string Pattern { get; }

    /// <summary>Gets the encrypted document that the capture replaces, relative to the root of the encrypted files.</summary>
    public string Document { get; }

    /// <summary>Gets the members of the root object that are left out, such as accounts.</summary>
    public IReadOnlyList<string>? OmitMembers { get; }

    /// <summary>Gets the number of recipients that the rule of the document must have, or <see langword="null"/>.</summary>
    public int? ExactRecipients { get; }

    /// <summary>Gets the encrypted files whose recipients must equal those of the document.</summary>
    public IReadOnlyList<string>? SameAudienceDocuments { get; }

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
