namespace SharedKernel.Workstation;

/// <summary>One file that a repository keeps for the home directory.</summary>
/// <param name="source">The file below the assets directory, with <c>/</c> separators.</param>
/// <param name="target">The file below the home directory, with <c>/</c> separators.</param>
/// <param name="kind">
/// How the target follows from the source: <c>managed</c>, <c>private</c>, <c>create</c>, <c>template</c>, <c>merge-json</c>,
/// <c>json-settings</c>, <c>codex-settings</c>, <c>terminal-settings</c>, <c>line</c>, <c>powershell-profile</c>, one of the kinds that
/// <see cref="GitDeclaration"/> describes, or a kind that the host of the step adds.
/// </param>
/// <param name="executable">Whether the owner can run the target. Only <c>managed</c> files can be executable.</param>
/// <param name="alias">The name of a symbolic link beside the target that leads to it, or <see langword="null"/>.</param>
/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
public sealed class HomeFile(string source, string target, string kind, bool executable = false, string? alias = null)
{
    /// <summary>Gets the file below the assets directory.</summary>
    public string Source { get; } = source ?? throw new ArgumentNullException(nameof(source));

    /// <summary>Gets the file below the home directory.</summary>
    public string Target { get; } = target ?? throw new ArgumentNullException(nameof(target));

    /// <summary>Gets how the target follows from the source.</summary>
    public string Kind { get; } = kind ?? throw new ArgumentNullException(nameof(kind));

    /// <summary>Gets whether the owner can run the target.</summary>
    public bool Executable { get; } = executable;

    /// <summary>Gets the name of the link beside the target, or <see langword="null"/>.</summary>
    public string? Alias { get; } = alias;

    /// <summary>Gets the alias as a path below the home directory, or <see langword="null"/>.</summary>
    internal string? AliasTarget => Alias is null ? null : Target[..(Target.LastIndexOf('/', StringComparison.Ordinal) + 1)] + Alias;

    /// <summary>Gets why the file is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !DeclarationRules.IsRelativePath(Source) => "source must be a path below the assets directory with / separators and without empty, . or .. segments.",
        _ when !DeclarationRules.IsRelativePath(Target) => "target must be a path below the home directory with / separators and without empty, . or .. segments.",
        _ when !DeclarationRules.IsName(Kind, "-") => "kind must be the name of a kind, made of letters, digits, and -.",
        _ when Executable && Kind != HomeFileKinds.Managed => "executable is only possible for the kind managed.",
        _ when Alias is not null && (!DeclarationRules.IsRelativePath(Alias) || Alias.Contains('/', StringComparison.Ordinal)) => "alias must be one file name.",
        _ => null,
    };
}
