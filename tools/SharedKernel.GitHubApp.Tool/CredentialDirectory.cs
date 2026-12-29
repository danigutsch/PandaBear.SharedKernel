namespace SharedKernel.GitHubApp.Tool;

/// <summary>
/// The one place that judges a credential directory that is already in use. A directory that <c>init</c> refuses is a
/// problem for <c>status</c> and a warning for a command that reads the credentials.
/// </summary>
internal static class CredentialDirectory
{
    /// <summary>Reports what <see cref="CredentialFiles.Inspect"/> does, and a symbolic link above the directory.</summary>
    /// <param name="files">The credential files.</param>
    /// <param name="home">The home directory, or an empty text when it is unknown.</param>
    /// <returns>One finding for each check; a problem makes the credentials unusable or unsafe.</returns>
    public static IReadOnlyList<CredentialFinding> Inspect(CredentialFiles files, string home) =>
        Link(files, home) is { } link && link != Path.TrimEndingDirectorySeparator(files.Directory)
            ? [new CredentialFinding(true, $"directory: '{files.Directory}' is reached through the symbolic link '{link}'; name the directory that it leads to"), .. files.Inspect()]
            : files.Inspect();

    /// <summary>
    /// Reads the credentials. Writes one warning line to <paramref name="error"/> first when a symbolic link is or leads to
    /// the directory, when group or others have a permission on it (not checked on Windows), or when that cannot be found
    /// out. Neither the check nor the write of the warning changes the outcome.
    /// </summary>
    /// <param name="files">The credential files.</param>
    /// <param name="home">The home directory, or an empty text when it is unknown.</param>
    /// <param name="error">Receives the warning.</param>
    /// <param name="cancellationToken">Cancels the write of the warning.</param>
    /// <returns>The identity, which the caller disposes.</returns>
    /// <exception cref="GitHubAppException">As <see cref="CredentialFiles.Load"/>.</exception>
    public static async Task<AppIdentity> Load(CredentialFiles files, string home, TextWriter error, CancellationToken cancellationToken)
    {
        if (Problem(files, home) is { } problem)
        {
            await Warn(error, $"warning: the credential directory '{files.Directory}' {problem}. The command goes on. Run status --directory on it for every problem.", cancellationToken).ConfigureAwait(false);
        }

        return files.Load();
    }

    private static async Task Warn(TextWriter error, string text, CancellationToken cancellationToken)
    {
        try
        {
            await CommandRun.Line(error, text, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // WHY: Standard error is closed or full, so there is no place left to say it, and a scheduled refresh of a
            // token must not stop for a warning. status reports the same problem.
        }
    }

    private static string? Problem(CredentialFiles files, string home)
    {
        var problems = new List<string>();
        try
        {
            var directory = Path.TrimEndingDirectorySeparator(files.Directory);
            var link = Link(files, home);
            if (link == directory)
            {
                // WHY: The mode that the file system reports here is the one of the link, which every user can read.
                return "is a symbolic link";
            }

            if (link is not null)
            {
                problems.Add($"is reached through the symbolic link '{link}'");
            }

            if (OperatingSystem.IsWindows() && Directory.Exists(directory) && !WindowsOwnerOnly.IsClosedDirectory(directory))
            {
                problems.Add(WindowsOwnerOnly.Refusal);
            }

            if (!OperatingSystem.IsWindows() && File.GetUnixFileMode(directory) is var mode && OwnerOnlyDirectory.LetsOthersIn(mode) && Directory.Exists(directory))
            {
                problems.Add($"has mode {TokenFilePath.Octal(mode)}, which lets group or others in");
            }
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // WHY: A missing directory has no mode to warn about, and the read that follows fails and names what is missing.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problems.Add($"could not be checked ({exception.Message.TrimEnd('.')})");
        }

        return problems.Count > 0 ? string.Join(" and ", problems) : null;
    }

    // WHY: These commands need no home directory for an absolute path, so an unknown one must not fail them. The walk
    // then starts at the root, as it does for every directory outside the home directory.
    private static string? Link(CredentialFiles files, string home) =>
        TokenFilePath.LinkedComponent(files.Directory, Path.IsPathFullyQualified(home) ? home : Path.GetPathRoot(files.Directory)!);
}
