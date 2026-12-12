using System.Runtime.Versioning;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Makes a directory read-only for its lifetime and restores its permissions when disposed.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class ReadOnlyDirectory : IDisposable
{
    private readonly string path;
    private readonly UnixFileMode original;

    /// <summary>Initializes a new instance of the <see cref="ReadOnlyDirectory"/> class and removes the write permission.</summary>
    /// <param name="path">The existing directory.</param>
    public ReadOnlyDirectory(string path)
    {
        this.path = path;
        original = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }

    /// <summary>The skip reason of a test that needs directory permissions to bind the process.</summary>
    public const string NotEnforcedReason = "Directory permissions are not enforced for this user or host.";

    /// <summary>
    /// Gets a value indicating whether the process honors directory permissions (a non-root Unix user), for <c>SkipUnless</c> conditions:
    /// the host capability <see cref="FileSystemProbes.AccessDenialCapability"/>.
    /// </summary>
    public static bool IsEnforced => HostCapabilities.Require(
        FileSystemProbes.AccessDenialCapability, !OperatingSystem.IsWindows() && Environment.UserName != "root", NotEnforcedReason);

    /// <inheritdoc />
    public void Dispose() => File.SetUnixFileMode(path, original);
}
