using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Tells whether the real age-keygen, sops and git programs are installed, so that the tests that need them can skip.</summary>
public static class RealPrograms
{
    /// <summary>Gets a value indicating whether age-keygen, sops and git are installed on a Unix-like system, the only kind that the sops adapter supports.</summary>
    public static bool Available => !OperatingSystem.IsWindows() && PathExecutableResolver.Default.Find("age-keygen") is not null && PathExecutableResolver.Default.Find("sops") is not null && PathExecutableResolver.Default.Find("git") is not null;
}
