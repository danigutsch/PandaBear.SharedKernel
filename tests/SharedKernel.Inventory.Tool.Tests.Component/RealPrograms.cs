using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>
/// Tells whether the real age-keygen, sops and git programs are installed, so that the tests that need them can skip, or fail when
/// <see cref="HostCapabilities.RequiredVariable"/> lists a missing program.
/// </summary>
public static class RealPrograms
{
    /// <summary>Gets a value indicating whether age-keygen, sops and git are installed on a Unix-like system, the only kind that the sops adapter supports.</summary>
    public static bool Available => !OperatingSystem.IsWindows() && (Installed("age-keygen") & Installed("sops") & Installed("git"));

    private static bool Installed(string command) =>
        HostCapabilities.Require(command, PathExecutableResolver.Default.Find(command) is not null, command + " is not installed.");
}
