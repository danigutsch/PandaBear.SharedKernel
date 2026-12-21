using System.Diagnostics;
using SharedKernel.Processes;
using SharedKernel.Testing;

namespace SharedKernel.Sandbox.Containers.Tests.Integration;

/// <summary>The Podman of this machine.</summary>
internal static class Podman
{
    /// <summary>The skip reason when it is missing.</summary>
    public const string MissingReason = "Podman is not installed.";

    /// <summary>Gets a value indicating whether it is installed.</summary>
    public static bool IsAvailable => HostCapabilities.Require("podman", OperatingSystem.IsLinux() && PathExecutableResolver.Default.Find("podman") is not null, MissingReason);

    /// <summary>Returns the commands of all containers, running or not.</summary>
    public static async Task<string> Containers(CancellationToken ct)
    {
        var start = new ProcessStartInfo(PathExecutableResolver.Default.Resolve("podman"), ["ps", "--all", "--no-trunc", "--format={{.Command}}"]);
        var listing = await new BoundedProcessRunner().Run(start, null, ct);
        return listing.StandardOutput;
    }
}
