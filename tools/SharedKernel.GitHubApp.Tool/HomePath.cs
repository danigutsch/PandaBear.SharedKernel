namespace SharedKernel.GitHubApp.Tool;

/// <summary>
/// Resolves a path that an option names. A shell leaves <c>~</c> in place after <c>=</c> and in quotes, and a file system
/// takes it for an ordinary name, so the tool reads it as the home directory itself.
/// </summary>
internal static class HomePath
{
    /// <summary>Returns the absolute path of <paramref name="value"/>: from the home directory for <c>~</c> and <c>~/</c>, and otherwise from the working directory.</summary>
    /// <exception cref="GitHubAppException">
    /// Another name follows <c>~</c>, or the home directory is unknown. Its kind is <see cref="GitHubAppFailure.InvalidInput"/>.
    /// </exception>
    public static string Resolve(string value, GitHubAppEnvironment environment) => value switch
    {
        ['~'] or ['~', '/', ..] => Path.GetFullPath(Path.Join(Root(environment.HomeDirectory), value[1..])),
        ['~', ..] => throw CommandRun.Invalid($"The path '{value}' is refused: only ~ and ~/ name a home directory, the one of this account. For a name that starts with ~, write ./ before it."),
        _ => Path.GetFullPath(value, environment.WorkingDirectory),
    };

    /// <summary>Returns the home directory without a trailing separator.</summary>
    /// <exception cref="GitHubAppException"><paramref name="home"/> is not absolute. Its kind is <see cref="GitHubAppFailure.InvalidInput"/>.</exception>
    public static string Root(string home) => Path.IsPathFullyQualified(home)
        ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(home))
        : throw CommandRun.Invalid("The home directory is unknown, so no path under it can be used.");
}
