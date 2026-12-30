namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>What a step says about a symbolic link in place of a file below the home directory.</summary>
internal static class SymbolicLinks
{
    /// <summary>
    /// Gets the part of the message that names the link. Linux opens each directory and then refuses the file, and every other system
    /// refuses the path before it opens anything.
    /// </summary>
    public static string Refusal { get; } =
        OperatingSystem.IsLinux() ? "a symbolic link is not followed" : "Symbolic links are not followed";
}
