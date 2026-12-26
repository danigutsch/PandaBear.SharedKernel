namespace SharedKernel.Workstation;

/// <summary>One value of a decrypted document, and the file of the home directory that holds it.</summary>
/// <param name="target">The file below the home directory, with <c>/</c> separators. Only its owner can read and write it.</param>
/// <param name="format">
/// How the file holds the value. <c>raw</c>: the text and nothing else. <c>git-identity</c>: a Git configuration with the <c>name</c>, the
/// <c>email</c>, and the optional <c>signingKey</c> of an object. <c>json-member</c>: one member of a JSON object, whose other members stay.
/// </param>
/// <param name="member">The value, as the names of the members that lead to it with <c>.</c> between them, such as <c>git.identity</c>.</param>
/// <param name="name">The member of the JSON object in the file. Only <c>json-member</c> has it.</param>
/// <param name="signingKeys">
/// The public signing keys of a <c>git-identity</c> without a <c>signingKey</c>, as <c>~/</c> paths. The file gets the first one that
/// exists, or else the last.
/// </param>
/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
public sealed class PrivateFile(string target, string format, string member, string? name = null, IReadOnlyList<string>? signingKeys = null)
{
    /// <summary>The format of a file that holds the text and nothing else.</summary>
    internal const string Raw = "raw";

    /// <summary>The format of a Git configuration with an identity.</summary>
    internal const string GitIdentity = "git-identity";

    /// <summary>The format of a JSON object with one delivered member.</summary>
    internal const string JsonMember = "json-member";

    /// <summary>Gets the file below the home directory.</summary>
    public string Target { get; } = target ?? throw new ArgumentNullException(nameof(target));

    /// <summary>Gets how the file holds the value.</summary>
    public string Format { get; } = format ?? throw new ArgumentNullException(nameof(format));

    /// <summary>Gets the path of the value in the document.</summary>
    public string Member { get; } = member ?? throw new ArgumentNullException(nameof(member));

    /// <summary>Gets the member of the JSON object in the file, or <see langword="null"/>.</summary>
    public string? Name { get; } = name;

    /// <summary>Gets the public signing keys as <c>~/</c> paths.</summary>
    public IReadOnlyList<string> SigningKeys { get; } = signingKeys ?? [];

    /// <summary>Gets why the file is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !DeclarationRules.IsRelativePath(Target) || Target.Contains('\\', StringComparison.Ordinal) =>
            "target must be a path below the home directory with / separators and without empty, . or .. segments.",
        _ when Format is not (Raw or GitIdentity or JsonMember) => $"format must be {Raw}, {GitIdentity}, or {JsonMember}.",
        _ when !Member.Split('.').All(static part => DeclarationRules.IsName(part, "_-")) => "member must be names of letters, digits, _, and - with . between them.",
        _ when (Format == JsonMember) != DeclarationRules.IsText(Name) || (Name is not null && Format != JsonMember) => $"name must be the member of the file for the format {JsonMember}, and missing otherwise.",
        _ when SigningKeys.Count != 0 && Format != GitIdentity => $"signingKeys is only possible for the format {GitIdentity}.",
        _ => GitDeclaration.SigningKeyProblem(SigningKeys),
    };
}
