using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>What the home files of the kinds <c>git-home</c>, <c>git-template</c>, <c>git-include</c>, and <c>git-credential</c> share.</summary>
/// <param name="recovery">
/// The start of the name of the owner-only directories beside each Git configuration that keep the journal and the replaced versions.
/// </param>
/// <param name="defaults">The installed file, below the home directory, that the global configuration includes first. <c>git-home</c> needs it.</param>
/// <param name="identity">
/// The file with the name and the e-mail address of the user, below the home directory. It can be missing. <c>git-home</c> includes it, and
/// <c>git-template</c> replaces a configuration with a name of its own only when the file has both.
/// </param>
/// <param name="credentials">The credential helpers that <c>git-home</c> includes, one for each address.</param>
/// <param name="signingKeys">
/// The public signing keys as <c>~/</c> paths. The first one that exists, or else the last, is the variable <c>gitSigningKey</c> of a
/// <c>git-template</c>.
/// </param>
/// <param name="keptVersions">How many replaced versions of each configuration stay in its recovery directory, from 1 to 1000.</param>
/// <exception cref="ArgumentNullException"><paramref name="recovery"/> is <see langword="null"/>.</exception>
public sealed class GitDeclaration(
    string recovery,
    string? defaults = null,
    string? identity = null,
    IReadOnlyList<GitCredentialDeclaration>? credentials = null,
    IReadOnlyList<string>? signingKeys = null,
    int keptVersions = GitDeclaration.DefaultKeptVersions)
{
    /// <summary>How many replaced versions stay without a setting.</summary>
    internal const int DefaultKeptVersions = 10;

    private const int MaxKeptVersions = 1000;

    /// <summary>What a path of an included file must be.</summary>
    internal const string FileRule = "a path below the home directory, made of letters, digits, ., _, -, and /";

    /// <summary>The only target of the kind <c>git-home</c>, which Git reads before <c>.gitconfig</c>.</summary>
    internal const string GlobalConfiguration = ".config/git/config";

    /// <summary>Gets the start of the names of the recovery directories.</summary>
    public string Recovery { get; } = recovery ?? throw new ArgumentNullException(nameof(recovery));

    /// <summary>Gets the file that the global configuration includes first, or <see langword="null"/>.</summary>
    public string? Defaults { get; } = defaults;

    /// <summary>Gets the file with the identity of the user, or <see langword="null"/>.</summary>
    public string? Identity { get; } = identity;

    /// <summary>Gets the credential helpers, one for each address.</summary>
    public IReadOnlyList<GitCredentialDeclaration> Credentials { get; } = credentials ?? [];

    /// <summary>Gets the public signing keys as <c>~/</c> paths.</summary>
    public IReadOnlyList<string> SigningKeys { get; } = signingKeys ?? [];

    /// <summary>Gets how many replaced versions of each configuration stay.</summary>
    public int KeptVersions { get; } = keptVersions;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !IsDirectoryName(Recovery) => "recovery must be a directory name that starts with ., made of letters, digits, ., _, and -.",
        _ when Defaults is not null && !IsFile(Defaults) => $"defaults must be {FileRule}.",
        _ when Identity is not null && (!IsFile(Identity) || Identity == Defaults) => $"identity must be {FileRule}, and not that of defaults.",
        _ when CredentialProblem(Credentials) is { } problem => problem,
        _ when KeptVersions is < 1 or > MaxKeptVersions => "keptVersions must be from 1 to 1000.",
        _ => SigningKeyProblem(SigningKeys),
    };

    /// <summary>Gets the files that the credential helpers include, which are the settings of no user.</summary>
    internal IReadOnlyList<string> CredentialFiles => [.. Credentials.SelectMany(static credential => (string[])[credential.Helper, credential.Reset])];

    private static string? CredentialProblem(IReadOnlyList<GitCredentialDeclaration> credentials)
    {
        HashSet<string> addresses = new(StringComparer.Ordinal);
        HashSet<string> files = new(StringComparer.Ordinal);
        for (var index = 0; index < credentials.Count; index++)
        {
            var credential = credentials[index];
            if (credential is null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"credentials[{index}] must not be null.");
            }

            if (credential.Problem is { } problem)
            {
                return string.Create(CultureInfo.InvariantCulture, $"credentials[{index}].{problem}");
            }

            if (!addresses.Add(credential.Address))
            {
                return $"credentials names {credential.Address} more than once.";
            }

            // WHY: each file sets the helper of one address only, so two entries cannot share one.
            if (!files.Add(credential.Helper) || !files.Add(credential.Reset))
            {
                return string.Create(CultureInfo.InvariantCulture, $"credentials[{index}] must have a helper and a reset that no other entry has.");
            }
        }

        return null;
    }

    /// <summary>Reports whether a path can stand in a Git configuration without quotes.</summary>
    internal static bool IsFile(string value) =>
        DeclarationRules.IsRelativePath(value) && value.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-' or '/');

    /// <summary>Returns the problem of the first signing key that is not a <c>~/</c> path, or <see langword="null"/>.</summary>
    internal static string? SigningKeyProblem(IReadOnlyList<string> keys) =>
        DeclarationRules.Entries(keys, "signingKeys", "a path that starts with ~/ and goes on with letters, digits, ., _, -, and /", static key =>
            key.StartsWith("~/", StringComparison.Ordinal) && IsFile(key[2..]));

    /// <summary>Returns the first signing key that exists, or else the last one, or <see langword="null"/> when none is declared.</summary>
    internal static string? SigningKey(IReadOnlyList<string> keys, string home) =>
        keys.FirstOrDefault(key => File.Exists(Path.Join(home, key[2..]))) ?? (keys.Count == 0 ? null : keys[^1]);

    /// <summary>Returns why a file needs something that the declaration does not have, or <see langword="null"/>.</summary>
    /// <param name="git">The declaration, or <see langword="null"/>.</param>
    /// <param name="files">The declared files.</param>
    internal static string? ProblemOf(GitDeclaration? git, IReadOnlyList<HomeFile> files)
    {
        for (var index = 0; index < files.Count; index++)
        {
            if (HomeFileKinds.IsGit(files[index].Kind) && Missing(git, files[index], files) is { } problem)
            {
                return string.Create(CultureInfo.InvariantCulture, $"files[{index}] of the kind {files[index].Kind} {problem}");
            }
        }

        return null;
    }

    private static string? Missing(GitDeclaration? git, HomeFile file, IReadOnlyList<HomeFile> files) => file.Kind switch
    {
        _ when git is null => "needs the property git.",
        HomeFileKinds.GitCredential => git.Credentials.All(credential => credential.Helper != file.Target) ? "must have the target of the helper of an entry of git.credentials." : null,
        HomeFileKinds.GitHome => MissingOfHome(git, file, files),
        _ => null,
    };

    private static string? MissingOfHome(GitDeclaration git, HomeFile file, IReadOnlyList<HomeFile> files)
    {
        if (file.Target != GlobalConfiguration)
        {
            return $"must have the target {GlobalConfiguration}.";
        }

        if (git.Defaults is null || git.Identity is null)
        {
            return "needs git.defaults and git.identity.";
        }

        // WHY: Git ignores an include that is missing, so nothing would report that the settings are not there.
        string?[] installed = [git.Defaults, .. git.CredentialFiles];
        var absent = installed.OfType<string>().FirstOrDefault(path => files.All(other => other.Target != path));
        return absent is null ? null : $"includes {absent}, which no file installs.";
    }

    private static bool IsDirectoryName(string name) =>
        name.Length > 1 && name[0] == '.' && char.IsAsciiLetterOrDigit(name[1]) && DeclarationRules.IsName(name, "._-");
}
