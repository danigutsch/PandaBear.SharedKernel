namespace SharedKernel.Repositories;

/// <summary>
/// Keeps the configuration of a repository away from the decisions of the person who signs. Whoever wrote the commits can
/// also write <c>.git/config</c>, so a setting there must not choose a key, trust, a program or the destination of a push.
/// </summary>
internal static class SigningConfiguration
{
    private const int MaxReported = 10;

    private static readonly string[] RefusedSections =
        ["credential.", "filter.", "gpg.", "hook.", "http.", "include.", "includeif.", "lfs.extension.", "protocol.", "url."];

    private static readonly string[] RefusedKeys =
    [
        "core.alternaterefscommand", "core.askpass", "core.gitproxy", "core.sshcommand", "extensions.partialclone",
        "push.gpgsign", "ssh.variant", "user.signingkey",
    ];

    private static readonly string[] RefusedRemoteKeys = [".receivepack", ".uploadpack", ".vcs", ".proxy", ".promisor", ".partialclonefilter"];

    /// <summary>
    /// Refuses a repository whose own configuration, or that of its worktree, holds a setting that belongs to the person. The
    /// check lists the configuration, which runs no program.
    /// </summary>
    /// <exception cref="InvalidOperationException">The repository has such a setting, or its configuration cannot be read.</exception>
    public static async Task RequireOperatorSettings(SigningGit git, CancellationToken cancellationToken)
    {
        var listed = await git.Read(["config", "--list", "--show-scope", "-z"], cancellationToken).ConfigureAwait(false);
        var refused = FindRefused(listed.Split('\0'));
        if (refused.Length > 0)
        {
            throw new InvalidOperationException(
                $"The configuration of this repository sets {string.Join(", ", refused)}. Whoever wrote the commits can write it, so it must not decide for you. "
                + "List the names with git config --local --name-only --list, and with --worktree instead of --local. Move a setting that you want to your own Git configuration, "
                + "where [includeIf \"gitdir:<path>/\"] limits it to one repository, and remove it here.");
        }
    }

    /// <summary>Returns the names of refused settings. A subsection becomes <c>*</c>, because it can hold a credential.</summary>
    private static string[] FindRefused(string[] fields) =>
    [
        .. fields.Chunk(2)
            .Where(static entry => entry is ["local" or "worktree", _])
            .Select(static entry => entry[1].Split('\n', 2)[0])
            .Where(static key => RefusedKeys.Contains(key, StringComparer.OrdinalIgnoreCase)
                || Array.Exists(RefusedSections, section => key.StartsWith(section, StringComparison.OrdinalIgnoreCase))
                || (key.StartsWith("remote.", StringComparison.OrdinalIgnoreCase)
                    && Array.Exists(RefusedRemoteKeys, name => key.EndsWith(name, StringComparison.OrdinalIgnoreCase))))
            .Select(HideSubsection)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxReported)
    ];

    private static string HideSubsection(string key)
    {
        var first = key.IndexOf('.', StringComparison.Ordinal);
        var last = key.LastIndexOf('.', StringComparison.Ordinal);
        return first == last ? key : key[..first] + ".*" + key[last..];
    }
}
