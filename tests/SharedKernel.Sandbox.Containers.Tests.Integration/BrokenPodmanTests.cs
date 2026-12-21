using SharedKernel.Processes;
using SharedKernel.Testing;

namespace SharedKernel.Sandbox.Containers.Tests.Integration;

/// <summary>Checks that a broken engine never looks like the result of a command.</summary>
public sealed class BrokenPodmanTests
{
    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task Nothing_runs_when_podman_has_root_privileges()
    {
        // Arrange
        using var podman = new ScriptedPodman(info: "echo false");

        // Act
        Func<Task> run = async () => await new PodmanSandbox(podman).Run(podman.Command, TestContext.Current.CancellationToken);

        // Assert
        var runException = await run.ShouldThrow<InvalidOperationException>();
        runException.Message.ShouldContain("rootless", StringComparison.Ordinal);
        podman.Calls.ShouldBe(["info"]);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task Nothing_runs_when_podman_does_not_say_where_it_keeps_containers()
    {
        // Arrange
        using var podman = new ScriptedPodman(info: "echo true");

        // Act
        Func<Task> run = async () => await new PodmanSandbox(podman).Run(podman.Command, TestContext.Current.CancellationToken);

        // Assert
        var runException = await run.ShouldThrow<InvalidOperationException>();
        runException.Message.ShouldContain("keeps containers", StringComparison.Ordinal);
        podman.Calls.ShouldBe(["info"]);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task Nothing_runs_when_a_disk_has_too_little_space_free()
    {
        // Arrange
        using var podman = new ScriptedPodman();
        var command = podman.Command with { Limits = new SandboxLimits { FreeDisk = long.MaxValue } };

        // Act
        Func<Task> run = async () => await new PodmanSandbox(podman).Run(command, TestContext.Current.CancellationToken);

        // Assert
        var runException = await run.ShouldThrow<InvalidOperationException>();
        runException.Message.ShouldContain("bytes free", StringComparison.Ordinal);
        podman.Calls.ShouldBe(["info"]);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task Nothing_runs_when_podman_does_not_answer()
    {
        // Arrange
        using var podman = new ScriptedPodman(info: "echo 'no storage' >&2; exit 125");

        // Act
        Func<Task> run = async () => await new PodmanSandbox(podman).Run(podman.Command, TestContext.Current.CancellationToken);

        // Assert
        var runException = await run.ShouldThrow<InvalidOperationException>();
        runException.Message.ShouldContain("no storage", StringComparison.Ordinal);
        podman.Calls.ShouldBe(["info"]);
    }

    [Fact]
    public async Task A_missing_podman_is_reported()
    {
        // Arrange
        using var podman = new ScriptedPodman();

        // Act
        Func<Task> run = async () => await new PodmanSandbox(new PathExecutableResolver(string.Empty, false)).Run(podman.Command, TestContext.Current.CancellationToken);

        // Assert
        var runException = await run.ShouldThrow<InvalidOperationException>();
        runException.Message.ShouldContain("podman", StringComparison.Ordinal);
    }

    [Theory(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData(126, "echo created 0")]
    [InlineData(125, "echo 'no such container' >&2; exit 125")]
    [InlineData(1, "echo 'no configuration' >&2; exit 1")]
    [InlineData(127, "echo running 0")]
    [InlineData(137, "echo running 0")]
    [InlineData(137, "echo exited 0")]
    [InlineData(137, "echo stopped 0")]
    public async Task An_exit_code_that_is_not_that_of_the_container_is_no_result(int exitCode, string inspect)
    {
        // Arrange
        using var podman = new ScriptedPodman(run: $"echo 'pasta failed' >&2; exit {exitCode}", inspect: inspect);

        // Act
        Func<Task> run = async () => await new PodmanSandbox(podman).Run(podman.Command, TestContext.Current.CancellationToken);

        // Assert
        var runException = await run.ShouldThrow<InvalidOperationException>();
        runException.Message.ShouldContain("pasta failed", StringComparison.Ordinal);
        podman.Calls.ShouldBe(["info", "run", "inspect", "rm"]);
    }

    [Theory(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData("echo 'Error: looks like podman' >&2; exit 125", "exited", 125)]
    [InlineData("exit 137", "exited", 137)]
    [InlineData("exit 1", "exited", 1)]
    [InlineData("exit 1", "stopped", 1)]
    public async Task A_failed_command_is_a_result(string script, string state, int exitCode)
    {
        // Arrange
        using var podman = new ScriptedPodman(run: script, inspect: $"echo {state} {exitCode}");

        // Act
        var result = await new PodmanSandbox(podman).Run(podman.Command, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(exitCode);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task A_container_that_cannot_be_removed_is_reported()
    {
        // Arrange
        using var podman = new ScriptedPodman(run: "exec sleep 60", remove: "echo 'storage is busy' >&2; exit 1");
        var command = podman.Command with { Limits = new SandboxLimits { Time = TimeSpan.FromSeconds(1) } };

        // Act
        Func<Task> run = async () => await new PodmanSandbox(podman).Run(command, TestContext.Current.CancellationToken);

        // Assert
        var runException = await run.ShouldThrow<InvalidOperationException>();
        runException.Message.ShouldContain("storage is busy", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task The_engine_is_checked_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var podman = new ScriptedPodman();
        var sandbox = new PodmanSandbox(podman);

        // Act
        await sandbox.Run(podman.Command, ct);
        await sandbox.Run(podman.Command, ct);

        // Assert
        podman.Calls.ShouldBe(["info", "run", "inspect", "rm", "run", "inspect", "rm"]);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task Podman_gets_only_the_variables_it_needs()
    {
        // Arrange
        using var podman = new ScriptedPodman(run: "/usr/bin/env");

        // Act
        var result = await new PodmanSandbox(podman).Run(podman.Command, TestContext.Current.CancellationToken);

        // Assert
        string[] shell = ["PWD", "SHLVL", "_", "OLDPWD"];
        var names = result.Output.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.Split('=')[0]);
        names.Except(PodmanEnvironment.Kept).Except(shell).ShouldBe(["CONTAINERS_CONF"]);
        result.Output.Text.ShouldContain("CONTAINERS_CONF=/dev/null\n", StringComparison.Ordinal);
    }

    [Theory(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData("exit 0", new[] { "info", "image" })]
    [InlineData("exit 1", new[] { "info", "image", "pull" })]
    public async Task Only_a_missing_image_is_downloaded(string image, string[] calls)
    {
        // Arrange
        using var podman = new ScriptedPodman(image: image);

        // Act
        await new PodmanSandbox(podman).Prepare(podman.Command.Image, TestContext.Current.CancellationToken);

        // Assert
        podman.Calls.ShouldBe(calls);
    }

    [Theory(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData("exit 1", "echo 'no such image' >&2; exit 125", "no such image")]
    [InlineData("echo 'broken storage' >&2; exit 125", "exit 0", "broken storage")]
    public async Task A_failed_download_is_reported(string image, string pull, string problem)
    {
        // Arrange
        using var podman = new ScriptedPodman(image: image, pull: pull);

        // Act
        Func<Task> prepare = async () => await new PodmanSandbox(podman).Prepare(podman.Command.Image, TestContext.Current.CancellationToken);

        // Assert
        var prepareException = await prepare.ShouldThrow<InvalidOperationException>();
        prepareException.Message.ShouldContain(problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_image_without_a_digest_is_not_downloaded()
    {
        // Arrange
        using var podman = new ScriptedPodman();

        // Act
        Func<Task> prepare = async () => await new PodmanSandbox(podman).Prepare("example.com/tools:latest", TestContext.Current.CancellationToken);

        // Assert
        await prepare.ShouldThrow<ArgumentException>();
        podman.Calls.ShouldBeEmpty();
    }
}
