namespace SharedKernel.Testing;

/// <summary>
/// Reports the operating system and privileges of the test process, for xUnit <c>SkipUnless</c> conditions. Each condition has a
/// skip reason beside it, and <c>SharedKernel.Testing.Xunit</c> names the common pairs, such as <c>[LinuxFact]</c>.
/// </summary>
public static class PlatformProbes
{
    /// <summary>The skip reason of a test that needs Linux.</summary>
    public const string NotLinuxReason = "The test needs Linux.";

    /// <summary>The skip reason of a test that needs a Unix host, any host but Windows.</summary>
    public const string NotUnixReason = "The test needs a Unix host; Windows lacks the file modes, names, links or shell it uses.";

    /// <summary>The skip reason of a test that needs Windows.</summary>
    public const string NotWindowsReason = "The test needs Windows.";

    /// <summary>The skip reason of a test that needs file permissions to bind the test process.</summary>
    public const string PermissionsNotBindingReason = "File permissions do not bind this process: the host is Windows or the process is privileged.";

    /// <summary>Gets a value indicating whether the process runs on Linux.</summary>
    public static bool IsLinux => OperatingSystem.IsLinux();

    /// <summary>Gets a value indicating whether the process runs on Windows.</summary>
    public static bool IsWindows => OperatingSystem.IsWindows();

    /// <summary>Gets a value indicating whether the process runs on a Unix host: any host but Windows.</summary>
    public static bool IsUnix => !OperatingSystem.IsWindows();

    /// <summary>
    /// Gets a value indicating whether the process runs on a Unix host without privileges, so file modes bind it: a file without read
    /// permission cannot be read. Unlike the operating-system probes, this is the host capability
    /// <see cref="FileSystemProbes.AccessDenialCapability"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">File modes do not bind the process and the run requires <see cref="FileSystemProbes.AccessDenialCapability"/>.</exception>
    public static bool IsUnprivilegedUnix => HostCapabilities.Require(
        FileSystemProbes.AccessDenialCapability,
        !OperatingSystem.IsWindows() && !Environment.IsPrivilegedProcess,
        PermissionsNotBindingReason);
}
