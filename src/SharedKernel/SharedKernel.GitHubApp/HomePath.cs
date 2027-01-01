namespace SharedKernel.GitHubApp;

/// <summary>
/// Resolves a path that an option names. A shell leaves <c>~</c> in place after <c>=</c> and in quotes, and a file system
/// takes it for an ordinary name, so the tool reads it as the home directory itself.
/// </summary>
public static class HomePath
{
    /// <summary>Returns the absolute path of <paramref name="value"/>: from the home directory for <c>~</c> and <c>~/</c>, and otherwise from the working directory.</summary>
    /// <param name="value">The path as a person wrote it.</param>
    /// <param name="home">The home directory, or an empty text when it is unknown.</param>
    /// <param name="workingDirectory">The absolute directory that a relative path starts from.</param>
    /// <returns>The absolute path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">
    /// Another name follows <c>~</c>, or the home directory is unknown. Its kind is <see cref="GitHubAppFailure.InvalidInput"/>.
    /// </exception>
    public static string Resolve(string value, string home, string workingDirectory) => value switch
    {
        ['~'] or ['~', '/', ..] => Path.GetFullPath(Path.Join(Root(home), value[1..])),
        ['~', ..] => throw GitHubAppException.Invalid($"The path '{value}' is refused: only ~ and ~/ name a home directory, the one of this account. For a name that starts with ~, write ./ before it."),
        _ => Path.GetFullPath(value, workingDirectory),
    };

    /// <summary>Returns the home directory without a trailing separator.</summary>
    /// <param name="home">The home directory, or an empty text when it is unknown.</param>
    /// <returns>The absolute path.</returns>
    /// <exception cref="GitHubAppException"><paramref name="home"/> is not absolute. Its kind is <see cref="GitHubAppFailure.InvalidInput"/>.</exception>
    public static string Root(string home) => Path.IsPathFullyQualified(home)
        ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(home))
        : throw GitHubAppException.Invalid("The home directory is unknown, so no path under it can be used.");
}
