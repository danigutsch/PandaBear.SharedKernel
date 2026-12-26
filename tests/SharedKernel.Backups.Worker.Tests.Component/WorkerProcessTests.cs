using System.Diagnostics;

namespace SharedKernel.Backups.Worker.Tests.Component;

/// <summary>Tests the built worker as a process.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupWorkerProcess")]
public sealed class WorkerProcessTests
{
    [Fact]
    public async Task A_worker_that_is_not_one_native_file_refuses_to_run()
    {
        // Arrange
        var program = Path.Join(AppContext.BaseDirectory, "SharedKernel.Backups.Worker" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        ProcessStartInfo startInfo = new(program, ["--identity"]) { UseShellExecute = false };

        // Act
        var output = await new BoundedProcessRunner().Run(startInfo, null, TestContext.Current.CancellationToken);

        // Assert
        output.ExitCode.ShouldBe(2);
        output.StandardOutput.ShouldBeEmpty();
        output.StandardError.ShouldContain("must be published with NativeAOT", StringComparison.Ordinal);
    }
}
