namespace SharedKernel.GitHubApp;

/// <summary>
/// The one place that judges a credential directory that is already in use. A directory that <c>init</c> refuses is a
/// problem for <c>status</c>, and a command that reads the credentials refuses it.
/// </summary>
public static class CredentialDirectory
{
    /// <summary>Reports what <see cref="CredentialFiles.Inspect"/> does, and a symbolic link above the directory.</summary>
    /// <param name="files">The credential files.</param>
    /// <param name="home">The home directory, or an empty text when it is unknown.</param>
    /// <returns>One finding for each check; a problem makes the credentials unusable or unsafe.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<CredentialFinding> Inspect(CredentialFiles files, string home)
    {
        ArgumentNullException.ThrowIfNull(files);
        return Link(files, home) is { } link && link != Path.TrimEndingDirectorySeparator(files.Directory)
            ? [new CredentialFinding(true, $"directory: '{files.Directory}' is reached through the symbolic link '{link}'; name the directory that it leads to"), .. files.Inspect()]
            : files.Inspect();
    }

    /// <summary>Reads the credentials from a directory that <c>init</c> accepts.</summary>
    /// <param name="files">The credential files.</param>
    /// <param name="home">The home directory, or an empty text when it is unknown.</param>
    /// <returns>The identity, which the caller disposes.</returns>
    /// <exception cref="GitHubAppException">A symbolic link leads to the directory, or as <see cref="CredentialFiles.Load"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
    public static AppIdentity Load(CredentialFiles files, string home)
    {
        ArgumentNullException.ThrowIfNull(files);
        return Link(files, home) is { } link && link != Path.TrimEndingDirectorySeparator(files.Directory)
            ? throw GitHubAppException.Invalid($"The directory '{files.Directory}' is refused: it is reached through the symbolic link '{link}'. Name the directory that it leads to.")
            : files.Load();
    }

    // WHY: These commands need no home directory for an absolute path, so an unknown one must not fail them. The walk
    // then starts at the root, as it does for every directory outside the home directory.
    private static string? Link(CredentialFiles files, string home) =>
        TokenFilePath.LinkedComponent(files.Directory, Path.IsPathFullyQualified(home) ? home : Path.GetPathRoot(files.Directory)!);
}
