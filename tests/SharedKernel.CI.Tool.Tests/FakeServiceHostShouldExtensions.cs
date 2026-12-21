using System.Runtime.Versioning;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Assertions on the services that a <see cref="FakeServiceHost"/> started.</summary>
[UnsupportedOSPlatform("windows")]
internal static class FakeServiceHostShouldExtensions
{
    /// <summary>Verifies that the service of <paramref name="project"/> is no longer running.</summary>
    public static void ShouldHaveStopped(this FakeServiceHost host, string project, string userMessage = "") =>
        host.IsRunning(project).ShouldBeFalse(userMessage);
}
