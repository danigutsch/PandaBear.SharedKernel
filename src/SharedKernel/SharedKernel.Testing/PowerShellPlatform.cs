namespace SharedKernel.Testing;

/// <summary>
/// The operating system a script run through <see cref="PowerShell"/> believes it runs on: the value of the automatic
/// variables <c>$IsWindows</c>, <c>$IsLinux</c> and <c>$IsMacOS</c>. Exactly one of them is true.
/// </summary>
public enum PowerShellPlatform
{
    /// <summary>The script sees <c>$IsWindows</c> as true.</summary>
    Windows,

    /// <summary>The script sees <c>$IsMacOS</c> as true.</summary>
    MacOS,

    /// <summary>The script sees <c>$IsLinux</c> as true.</summary>
    Linux,
}
