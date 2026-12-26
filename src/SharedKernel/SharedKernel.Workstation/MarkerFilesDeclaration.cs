namespace SharedKernel.Workstation;

/// <summary>The empty files of the system whose mere presence is a setting of a program.</summary>
/// <param name="paths">
/// The exact paths, at least one: <c>/etc/containers/nodocker</c>, which turns the notice of the <c>docker</c> command of Podman off, or
/// <c>/etc/cloud/cloud-init.disabled</c>, which keeps cloud-init from running at the next start. No other path is accepted.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
public sealed class MarkerFilesDeclaration(IReadOnlyList<string> paths)
{
    private static readonly string[] Known = ["/etc/cloud/cloud-init.disabled", "/etc/containers/nodocker"];

    /// <summary>Gets the exact paths.</summary>
    public IReadOnlyList<string> Paths { get; } = paths ?? throw new ArgumentNullException(nameof(paths));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => Paths.Count == 0
        ? "paths must have at least one path."
        : DeclarationRules.Entries(Paths, "paths", string.Join(" or ", Known), static path => Known.Contains(path, StringComparer.Ordinal));
}
