namespace SharedKernel.RepoConfig.Tests;

/// <summary>Skip conditions for tests that need POSIX file permissions that bind the current user.</summary>
internal static class PosixTestSupport
{
    /// <summary>The skip reason of a test that needs POSIX file permissions to bind the current user.</summary>
    public const string UnrestrictedReason = "Needs POSIX permissions that bind the current user.";

    /// <summary>Gets whether file modes exist and the current user cannot bypass them.</summary>
    public static bool CanRestrictPermissions => !OperatingSystem.IsWindows() && !string.Equals(Environment.UserName, "root", StringComparison.Ordinal);
}
