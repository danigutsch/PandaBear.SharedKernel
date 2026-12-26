namespace SharedKernel.Workstation;

/// <summary>The files in <c>.ssh</c> that hold the declared hosts of the SSH client. Only the step writes to them.</summary>
/// <param name="fragment">The file name of the host blocks, which the user's <c>config</c> includes.</param>
/// <param name="knownHosts">The file name of the pinned host keys.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class SshClientDeclaration(string fragment, string knownHosts)
{
    private static readonly HashSet<string> Taken = new(StringComparer.OrdinalIgnoreCase)
    {
        "config", "authorized_keys", "authorized_keys2", "known_hosts", "known_hosts2", "known_hosts.old", "environment", "rc", "agent",
    };

    /// <summary>Gets the file name of the host blocks.</summary>
    public string Fragment { get; } = fragment ?? throw new ArgumentNullException(nameof(fragment));

    /// <summary>Gets the file name of the pinned host keys.</summary>
    public string KnownHosts { get; } = knownHosts ?? throw new ArgumentNullException(nameof(knownHosts));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => FileProblem(Fragment, "fragment")
        ?? FileProblem(KnownHosts, "knownHosts")
        ?? (string.Equals(Fragment, KnownHosts, StringComparison.OrdinalIgnoreCase) ? "knownHosts must differ from fragment." : null);

    private static string? FileProblem(string name, string property) =>
        !SshText.IsToken(name) || Taken.Contains(name) || name.StartsWith("id_", StringComparison.OrdinalIgnoreCase)
            ? $"{property} must be a file name of its own in .ssh, made of letters, digits, ., _, and -, and not one that SSH uses."
            : null;
}
