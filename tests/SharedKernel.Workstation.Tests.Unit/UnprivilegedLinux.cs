namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>The condition of a test that needs Linux and file modes that bind the process.</summary>
public static class UnprivilegedLinux
{
    /// <summary>Why the test skips.</summary>
    public const string Reason = "The test needs Linux and an account without privileges.";

    /// <summary>Gets a value indicating whether the host is Linux and the process has no privileges.</summary>
    public static bool IsHost => PlatformProbes.IsLinux && PlatformProbes.IsUnprivilegedUnix;
}
