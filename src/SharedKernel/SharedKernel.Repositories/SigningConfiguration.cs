namespace SharedKernel.Repositories;

/// <summary>
/// Keeps the configuration of a repository away from the decisions of the person who signs. Whoever wrote the commits can
/// also write <c>.git/config</c>, so a setting there must not choose a key, trust, a program or the destination of a push. An
/// alias counts as a program: Git runs <c>alias.credential-name</c> for a credential helper <c>name</c> that is not installed.
/// The same holds for a file of the person's own configuration that is inside the repository.
/// </summary>
internal static class SigningConfiguration
{
    private const int MaxReported = 10;
    private const string FileOrigin = "file:";

    private static readonly string[] RefusedSections =
        ["alias.", "credential.", "filter.", "gpg.", "hook.", "http.", "include.", "includeif.", "protocol.", "url."];

    private static readonly string[] RefusedKeys =
    [
        "core.alternaterefscommand", "core.askpass", "core.gitproxy", "core.sshcommand", "extensions.partialclone",
        "push.gpgsign", "ssh.variant", "user.signingkey",
    ];

    private static readonly string[] RefusedRemoteKeys = [".receivepack", ".uploadpack", ".vcs", ".proxy", ".promisor", ".partialclonefilter"];

    /// <summary>
    /// Refuses a repository whose own configuration, or that of its worktree, holds a setting that belongs to the person, and
    /// a configuration of the person that reads a file or names a program inside the repository. The check lists the
    /// configuration, which runs no program.
    /// </summary>
    /// <exception cref="InvalidOperationException">The repository has such a setting, file or program, or the configuration cannot be read.</exception>
    public static async Task RequireOperatorSettings(SigningGit git, CancellationToken cancellationToken)
    {
        var entries = Parse(await git.Read(["config", "--list", "--show-scope", "--show-origin", "-z"], cancellationToken).ConfigureAwait(false));
        RequireRepositorySettings(entries);
        var own = entries.Where(static entry => !entry.IsOfRepository).ToArray();
        if (own.Select(static entry => entry.Origin).Distinct(StringComparer.Ordinal)
            .FirstOrDefault(origin => IsInside(git, origin)) is { } inside)
        {
            throw new InvalidOperationException(
                $"Your own Git configuration reads a file inside the repository, which whoever wrote the commits can write, or a file that cannot be resolved: {inside}. "
                + "Keep that file outside of the repository, and do not link or include it from there.");
        }

        SigningPrograms.RequireOutside(git, own);
    }

    /// <summary>Refuses only the settings of the repository, for the time in which its directories are not known.</summary>
    /// <exception cref="InvalidOperationException">The repository has a setting that belongs to the person, or the configuration cannot be read.</exception>
    public static async Task RequireRepositorySettings(SigningGit git, CancellationToken cancellationToken) =>
        RequireRepositorySettings(Parse(await git.Read(["config", "--list", "--show-scope", "--show-origin", "-z"], cancellationToken).ConfigureAwait(false)));

    private static bool IsInside(SigningGit git, string origin) =>
        origin.StartsWith(FileOrigin, StringComparison.Ordinal) && !git.Directories.IsOutside(Path.GetFullPath(origin[FileOrigin.Length..], git.Directory));

    /// <summary>Reads the scope, the origin and the setting of each entry, which end with a null character each.</summary>
    /// <exception cref="InvalidOperationException">Git wrote something else.</exception>
    private static SigningSetting[] Parse(string listed)
    {
        var fields = listed.Split('\0');
        var entries = fields[..^1].Chunk(3).ToArray();
        return fields.Length % 3 == 1 && fields[^1].Length == 0 && Array.TrueForAll(entries, static entry => IsKnown(entry[0], entry[1]))
            ? [.. entries.Select(static entry => Read(entry[0], entry[1], entry[2].Split('\n', 2)))]
            : throw new InvalidOperationException("Git returned an invalid configuration list.");
    }

    private static SigningSetting Read(string scope, string origin, string[] setting) =>
        new(scope, origin, setting[0], setting.Length > 1 ? setting[1] : string.Empty);

    private static bool IsKnown(string scope, string origin) =>
        scope is "system" or "global" or "local" or "worktree" or "command"
        && (origin is "command line:" or "standard input:" || (origin.StartsWith(FileOrigin, StringComparison.Ordinal) && origin.Length > FileOrigin.Length));

    private static void RequireRepositorySettings(SigningSetting[] entries)
    {
        var refused = FindRefused(entries);
        if (refused.Length > 0)
        {
            throw new InvalidOperationException(
                $"The configuration of this repository sets {string.Join(", ", refused)}. Whoever wrote the commits can write it, so it must not decide for you. "
                + "List the names with git config --local --name-only --list, and with --worktree instead of --local. Move a setting that you want to your own Git configuration, "
                + "where [includeIf \"gitdir:<path>/\"] limits it to one repository, and remove it here.");
        }
    }

    /// <summary>Returns the names of refused settings without their subsections.</summary>
    private static string[] FindRefused(SigningSetting[] entries) =>
    [
        .. entries.Where(static entry => entry.IsOfRepository && IsRefused(entry.Key))
            .Select(static entry => entry.SafeKey)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxReported)
    ];

    private static bool IsRefused(string key) =>
        RefusedKeys.Contains(key, StringComparer.OrdinalIgnoreCase)
        || Array.Exists(RefusedSections, section => key.StartsWith(section, StringComparison.OrdinalIgnoreCase))
        || (key.StartsWith("lfs.", StringComparison.OrdinalIgnoreCase) && !IsHarmlessLfsKey(key))
        || (key.StartsWith("remote.", StringComparison.OrdinalIgnoreCase)
            && Array.Exists(RefusedRemoteKeys, name => key.EndsWith(name, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Returns whether Git LFS writes the key itself: the version of its repository format, or how a server authenticates.</summary>
    private static bool IsHarmlessLfsKey(string key) =>
        key.Equals("lfs.repositoryformatversion", StringComparison.OrdinalIgnoreCase)
        || (key.EndsWith(".access", StringComparison.OrdinalIgnoreCase) && key.Length > "lfs.".Length + ".access".Length);
}
