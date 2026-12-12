namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tells tests whether the real <c>dpkg-query</c> is available.</summary>
internal static class DpkgProbe
{
    /// <summary>The skip reason of a test that needs the real <c>dpkg-query</c>.</summary>
    public const string NotInstalledReason = "dpkg-query is not installed.";

    /// <summary>The absolute path of <c>dpkg-query</c>.</summary>
    public const string Path = "/usr/bin/dpkg-query";

    /// <summary>Gets a value indicating whether <c>dpkg-query</c> is installed.</summary>
    public static bool IsInstalled => File.Exists(Path);
}
