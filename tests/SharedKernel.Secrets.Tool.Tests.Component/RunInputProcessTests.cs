using System.Diagnostics;
using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Runs the actual executable with <c>run --value-stdin</c> and a real program.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
[UnsupportedOSPlatform("windows")]
public sealed class RunInputProcessTests
{
    [LinuxFact]
    public async Task The_program_cannot_reach_the_input_that_held_the_value()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        repository.Write("value", "hunter2\n");

        // WHY: Opening the descriptor again would read a file from its start, which reading the inherited descriptor would not show.
        var client = RunCommandLine.Script(repository, "client", "cat /proc/self/fd/0 > seen; cat >> seen; printf %s \"$CLIENT_KEY\" > received; exit 5");
        ProcessStartInfo start = new("/bin/sh") { WorkingDirectory = repository.Root };
        foreach (var word in (string[])["-c", "exec \"$0\" \"$@\" < value", RunInputProcess.Tool, .. RunInputProcess.Words(client)])
        {
            start.ArgumentList.Add(word);
        }

        // Act
        using var tool = Process.Start(start).ShouldNotBeNull();
        await tool.WaitForExitAsync(TestContext.Current.CancellationToken);

        // Assert
        tool.ExitCode.ShouldBe(5);
        var received = await repository.Read("received");
        received.ShouldBe("hunter2");
        var seen = await repository.Read("seen");
        seen.ShouldBe(string.Empty);
    }

    [LinuxFact]
    public async Task A_closed_standard_input_starts_nothing()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var client = RunCommandLine.Script(repository, "client", "echo started > started");
        ProcessStartInfo start = new("/bin/sh", ["-c", "exec \"$0\" \"$@\" <&-", RunInputProcess.Tool, .. RunInputProcess.Words(client)]) { WorkingDirectory = repository.Root };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        // Act
        using var tool = Process.Start(start).ShouldNotBeNull();
        await tool.WaitForExitAsync(timeout.Token);

        // Assert
        tool.ExitCode.ShouldNotBe(0, "the .NET runtime ends before the tool runs, with an exit code of its own");
        repository.PathOf("started").ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task A_signal_lets_the_program_end_by_itself()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var client = RunCommandLine.Script(repository, "client", "trap 'exit 42' TERM; echo ready > ready; for i in $(seq 1200); do sleep 0.05; done");
        using var tool = RunInputProcess.Start(repository, client);
        await tool.StandardInput.WriteAsync("hunter2\n".AsMemory(), TestContext.Current.CancellationToken);
        tool.StandardInput.Close();
        while (!File.Exists(repository.PathOf("ready")) && !tool.HasExited)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }

        // Act
        await RunInputProcess.Terminate(tool);

        // Assert
        tool.ExitCode.ShouldBe(42);
    }

    [LinuxFact]
    public async Task A_signal_before_the_value_arrives_starts_nothing()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var client = RunCommandLine.Script(repository, "client", "echo started > started");
        using var tool = RunInputProcess.Start(repository, client);

        // WHY: A Linux pipe holds 64 KiB, so one byte more is accepted only after the tool started to read, and it is below what the tool reads at most.
        await tool.StandardInput.BaseStream.WriteAsync(new byte[(64 * 1024) + 1], TestContext.Current.CancellationToken);
        await tool.StandardInput.BaseStream.FlushAsync(TestContext.Current.CancellationToken);

        // Act
        await RunInputProcess.Terminate(tool);

        // Assert
        tool.ExitCode.ShouldBe(RunExitCodes.NotStarted);
        repository.PathOf("started").ShouldNotExistAsFile();
    }
}
