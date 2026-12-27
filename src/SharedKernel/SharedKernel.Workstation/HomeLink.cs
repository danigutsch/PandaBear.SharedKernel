namespace SharedKernel.Workstation;

/// <summary>A symbolic link in the declared directory of the home directory.</summary>
/// <param name="name">The file name of the link.</param>
/// <param name="target">What the link holds: an absolute path, or a path below the directory of the link.</param>
/// <param name="mayBeMissing">Whether the link is also created while nothing exists where it leads, for a program that something else installs later.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class HomeLink(string name, string target, bool mayBeMissing = false)
{
    /// <summary>Gets the file name of the link.</summary>
    public string Name { get; } = name ?? throw new ArgumentNullException(nameof(name));

    /// <summary>Gets what the link holds.</summary>
    public string Target { get; } = target ?? throw new ArgumentNullException(nameof(target));

    /// <summary>Gets whether the link is also created while nothing exists where it leads.</summary>
    public bool MayBeMissing { get; } = mayBeMissing;

    /// <summary>Gets why the link is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !DeclarationRules.IsRelativePath(Name) || Name.Contains('/', StringComparison.Ordinal) => "name must be one file name.",
        _ when !DeclarationRules.IsRelativePath(Target) && !IsAbsolute(Target) => "target must be an absolute path or a path below the directory of the link.",
        _ when Name == Target => "target must not be the link itself.",
        _ => null,
    };

    private static bool IsAbsolute(string value) =>
        value.StartsWith('/', StringComparison.Ordinal) && DeclarationRules.IsRelativePath(value[1..]);
}
