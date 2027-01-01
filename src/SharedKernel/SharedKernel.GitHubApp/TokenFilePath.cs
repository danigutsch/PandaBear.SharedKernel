using System.Globalization;

namespace SharedKernel.GitHubApp;

/// <summary>
/// The rules of the place that a refreshed token file is kept in: a directory of its own under the home directory, which
/// only the owner can use and which no symbolic link leads to. The rules read metadata only, never the token.
/// </summary>
public static class TokenFilePath
{
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode OwnerDirectory = OwnerFile | UnixFileMode.UserExecute;

    /// <summary>How far a file system's modification time may lie ahead of the clock.</summary>
    private static readonly TimeSpan TimeGranularity = TimeSpan.FromSeconds(2);

    /// <summary>Resolves the token file that the settings name, from its text alone.</summary>
    /// <param name="tokenFile">An absolute path, or one that starts with <c>~/</c>.</param>
    /// <param name="home">The home directory.</param>
    /// <param name="refused">
    /// Absolute directories that the token file must not be or be under, and that its directory must not hold: whoever may
    /// read the token directory must not reach them through it. They are compared as written.
    /// </param>
    /// <returns>The absolute path of the token file.</returns>
    /// <exception cref="GitHubAppException">
    /// The path is relative, is not in its shortest form, ends in a separator, is outside the home directory or directly in
    /// it, is under a refused directory, or is in a directory that holds one. Its kind is <see cref="GitHubAppFailure.InvalidInput"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="tokenFile"/> is <see langword="null"/>.</exception>
    public static string Resolve(string tokenFile, string home, IReadOnlyList<string> refused)
    {
        ArgumentNullException.ThrowIfNull(tokenFile);
        home = HomePath.Root(home);
        var path = tokenFile is ['~', '/', ..] ? Path.Combine(home, tokenFile[2..].Replace('/', Path.DirectorySeparatorChar)) : tokenFile;
        if (path.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path || Path.EndsInDirectorySeparator(path))
        {
            throw GitHubAppException.Invalid("The token file must be an absolute file path or start with ~/, without '.' or '..' parts.");
        }

        if (!IsUnder(Path.GetDirectoryName(path)!, home))
        {
            throw GitHubAppException.Invalid("The token file must be in its own directory under the home directory, which keeps it out of world-writable locations.");
        }

        var own = Path.GetDirectoryName(path)!;
        return refused.FirstOrDefault(directory => path == Path.TrimEndingDirectorySeparator(directory) || IsUnder(path, directory) || IsUnder(directory, own)) is { } hidden
            ? throw GitHubAppException.Invalid($"The token file must not be under '{hidden}', nor in a directory that holds it.")
            : path;
    }

    /// <summary>
    /// Finds the first existing part of <paramref name="path"/> that is a symbolic link, the file included. The parts are
    /// those below the home directory, or below the root for a path outside it.
    /// </summary>
    /// <param name="path">The absolute path.</param>
    /// <param name="home">The home directory.</param>
    /// <returns>The absolute path of the link, or <see langword="null"/> when there is none.</returns>
    /// <exception cref="GitHubAppException"><paramref name="home"/> is not absolute. Its kind is <see cref="GitHubAppFailure.InvalidInput"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public static string? LinkedComponent(string path, string home)
    {
        ArgumentNullException.ThrowIfNull(path);
        home = HomePath.Root(home);
        var current = IsUnder(path, home) ? home : Path.GetPathRoot(path)!;
        foreach (var part in Path.GetRelativePath(current, path).Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            if (new FileInfo(current).LinkTarget is not null)
            {
                return current;
            }
        }

        return null;
    }

    /// <summary>Creates the directory of the token file with mode 0700 when it is missing, and refuses a place that is not the owner's alone.</summary>
    /// <param name="path">The absolute path of the token file.</param>
    /// <param name="home">The home directory.</param>
    /// <exception cref="GitHubAppException">
    /// A part of the path is a symbolic link, the path names a directory, or group or others have access to the directory (not checked on Windows).
    /// Its kind is <see cref="GitHubAppFailure.InvalidInput"/>.
    /// </exception>
    /// <exception cref="IOException">The directory cannot be created.</exception>
    public static void Prepare(string path, string home)
    {
        RequireNoLink(path, home);
        if (Directory.Exists(path))
        {
            throw GitHubAppException.Invalid($"The token file '{path}' is refused: it is a directory.");
        }

        var directory = Path.GetDirectoryName(path)!;
        if (OperatingSystem.IsWindows())
        {
            if (!Directory.Exists(directory))
            {
                WindowsOwnerOnly.CreateDirectory(directory);
            }
            else if (!WindowsOwnerOnly.IsClosedDirectory(directory))
            {
                throw GitHubAppException.Invalid($"The token file '{path}' is refused: its directory {WindowsOwnerOnly.Refusal}.");
            }

            return;
        }

        Directory.CreateDirectory(directory, OwnerDirectory);
        var mode = File.GetUnixFileMode(directory);
        if (OwnerOnlyDirectory.LetsOthersIn(mode))
        {
            throw GitHubAppException.Invalid($"The token file '{path}' is refused: its directory has mode {Octal(mode)}, which lets group or others in; expected mode 0700.");
        }
    }

    /// <summary>Proves that <paramref name="path"/> holds <paramref name="token"/> as an owner-only file that no symbolic link leads to.</summary>
    /// <param name="path">The absolute path of the token file.</param>
    /// <param name="home">The home directory.</param>
    /// <param name="token">The token that was written.</param>
    /// <exception cref="GitHubAppException">The file is not that. The message never repeats the token.</exception>
    public static void RequireHolds(string path, string home, string token)
    {
        RequireNoLink(path, home);
        if (!string.Equals(TokenFile.Read(path), token, StringComparison.Ordinal))
        {
            throw new GitHubAppException($"The token file '{path}' does not hold the token that was written to it; something else replaced it.");
        }
    }

    /// <summary>
    /// Reports whether the token file exists, whether a symbolic link leads to it, whether its mode and the mode of its
    /// directory keep group and others out (on Windows, other accounts), and its age.
    /// </summary>
    /// <param name="path">The absolute path of the token file.</param>
    /// <param name="home">The home directory.</param>
    /// <param name="maxAge">The age from which the file shows a missed refresh, or <see langword="null"/> to accept any age.</param>
    /// <param name="now">The time to measure the age from.</param>
    /// <returns>One finding for each check; a problem makes the file unusable, unsafe or stale.</returns>
    public static IReadOnlyList<CredentialFinding> Inspect(string path, string home, TimeSpan? maxAge, DateTimeOffset now)
    {
        if (LinkedComponent(path, home) is { } linked)
        {
            return [new CredentialFinding(true, $"token file: '{linked}' is a symbolic link; the file and its directories must not be links")];
        }

        if (!File.Exists(path))
        {
            return [new CredentialFinding(true, $"token file: '{path}' does not exist")];
        }

        var findings = new List<CredentialFinding>();
        if (OperatingSystem.IsWindows())
        {
            if (!WindowsOwnerOnly.IsClosedDirectory(Path.GetDirectoryName(path)!))
            {
                findings.Add(new CredentialFinding(true, $"token directory: {WindowsOwnerOnly.Refusal}"));
            }

            if (!WindowsOwnerOnly.IsClosedFile(path))
            {
                findings.Add(new CredentialFinding(true, $"token file: {WindowsOwnerOnly.Refusal}"));
            }
        }
        else
        {
            findings.Add(Mode("token directory", File.GetUnixFileMode(Path.GetDirectoryName(path)!), OwnerDirectory));
            findings.Add(Mode("token file", File.GetUnixFileMode(path), OwnerFile));
        }

        var age = now - File.GetLastWriteTimeUtc(path);
        if (age < -TimeGranularity)
        {
            findings.Add(new CredentialFinding(true, "token file: last written in the future, so its age is unknown"));
        }
        else if (maxAge is { } limit)
        {
            findings.Add(age > limit
                ? new CredentialFinding(true, $"token file: last written {Text(age)} ago, which is longer than the {Text(limit)} of --max-age; a refresh was missed")
                : new CredentialFinding(false, $"token file: last written {Text(age)} ago"));
        }

        return findings;
    }

    /// <summary>Refuses a path that a symbolic link leads to.</summary>
    /// <param name="path">The absolute path of the token file.</param>
    /// <param name="home">The home directory.</param>
    /// <exception cref="GitHubAppException">A part of the path is a symbolic link. Its kind is <see cref="GitHubAppFailure.InvalidInput"/>.</exception>
    public static void RequireNoLink(string path, string home)
    {
        if (LinkedComponent(path, home) is { } linked)
        {
            throw GitHubAppException.Invalid($"The token file '{path}' is refused: '{linked}' is a symbolic link; the file and its directories must not be links.");
        }
    }

    private static CredentialFinding Mode(string what, UnixFileMode mode, UnixFileMode allowed)
    {
        var isWide = allowed == OwnerDirectory ? OwnerOnlyDirectory.LetsOthersIn(mode) : (mode & ~allowed) != 0;
        return isWide
            ? new CredentialFinding(true, $"{what}: mode {Octal(mode)} is wider than {Octal(allowed)}")
            : new CredentialFinding(false, $"{what}: mode {Octal(mode)}");
    }

    /// <summary>Writes a mode as four octal digits, such as <c>0700</c>.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The digits.</returns>
    public static string Octal(UnixFileMode mode) => Convert.ToString((int)mode, 8).PadLeft(4, '0');

    private static string Text(TimeSpan duration) =>
        TimeSpan.FromSeconds(Math.Max(0, Math.Floor(duration.TotalSeconds))).ToString("c", CultureInfo.InvariantCulture);

    private static bool IsUnder(string path, string directory) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar, StringComparison.Ordinal);
}
