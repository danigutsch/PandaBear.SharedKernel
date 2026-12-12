namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Skip conditions for tests that need POSIX file permissions that bind the current user.</summary>
internal static class PosixTestSupport
{
    /// <summary>The skip reason of a test that needs POSIX file permissions to bind the current user.</summary>
    public const string UnrestrictedReason = "Needs POSIX permissions that bind the current user.";

    /// <summary>
    /// Gets whether file modes exist and the current user cannot bypass them, the host capability
    /// <see cref="FileSystemProbes.AccessDenialCapability"/>.
    /// </summary>
    public static bool CanRestrictPermissions => HostCapabilities.Require(
        FileSystemProbes.AccessDenialCapability,
        !OperatingSystem.IsWindows() && !string.Equals(Environment.UserName, "root", StringComparison.Ordinal),
        UnrestrictedReason);
}
