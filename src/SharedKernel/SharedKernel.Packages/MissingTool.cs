namespace SharedKernel.Packages;

/// <summary>A package manager with declared packages whose program was not found or cannot be used.</summary>
public sealed class MissingTool
{
    /// <summary>Creates the entry for a program that was not found.</summary>
    internal MissingTool(PackageManagerKind manager, string executable, string? detail = null)
    {
        Manager = manager;
        Executable = executable;
        Detail = detail;
    }

    /// <summary>Gets the package manager whose packages are declared.</summary>
    public PackageManagerKind Manager { get; }

    /// <summary>Gets the program name that was looked for, such as <c>dpkg-query</c> for apt.</summary>
    public string Executable { get; }

    /// <summary>Gets why the program cannot be used on this host, or <see langword="null"/> when it was not found on <c>PATH</c>.</summary>
    public string? Detail { get; }
}
