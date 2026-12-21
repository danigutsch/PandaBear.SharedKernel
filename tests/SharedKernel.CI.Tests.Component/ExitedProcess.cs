using System.Diagnostics;

namespace SharedKernel.CI.Tests.Component;

/// <summary>Assertions on a process that should be gone.</summary>
internal static class ExitedProcess
{
    /// <summary>Verifies that no process with <paramref name="processId"/> is running.</summary>
    public static void ShouldNotBeRunning(int processId)
    {
        var lookup = () => Process.GetProcessById(processId);
        lookup.ShouldThrow<ArgumentException>();
    }
}
