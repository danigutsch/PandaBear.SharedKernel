namespace SharedKernel.Workstation;

/// <summary>A file of the repository that root installs below <c>/etc</c>.</summary>
/// <param name="source">The path of the source below the root of the repository, with <c>/</c> separators.</param>
/// <param name="target">The absolute path below <c>/etc</c>.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class SystemFileEntry(string source, string target)
{
    /// <summary>Gets the path of the source below the root of the repository.</summary>
    public string Source { get; } = source ?? throw new ArgumentNullException(nameof(source));

    /// <summary>Gets the absolute path below <c>/etc</c>.</summary>
    public string Target { get; } = target ?? throw new ArgumentNullException(nameof(target));

    /// <summary>Gets why the entry is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !DeclarationRules.IsRelativePath(Source) => "source must be a path below the root of the repository.",
        _ when !Target.StartsWith("/etc/", StringComparison.Ordinal) || !DeclarationRules.IsRelativePath(Target[1..]) => "target must be an absolute path below /etc.",
        _ => null,
    };
}
