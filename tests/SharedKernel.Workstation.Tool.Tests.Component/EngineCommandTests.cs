namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the <c>engine</c> commands and their exit codes.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class EngineCommandTests
{
    private const string Address = "ssh://example@server.example.invalid:2222/run/user/1234/podman/podman.sock";

    private const string Section = """
        "engine": {
          "server": { "forbiddenUnits": ["example-relay.service"] },
          "client": {
            "connection": "example",
            "user": "example",
            "host": "server.example.invalid",
            "port": 2222,
            "socketPath": "/run/user/1234/podman/podman.sock",
            "identityFile": "/example/id_example"
          }
        }
        """;

    private const string PipeSection = """
        "engine": {
          "client": {
            "connection": "example",
            "user": "example",
            "host": "127.0.0.1",
            "socketPath": "/run/user/1234/podman/podman.sock",
            "identityFile": "~/id_example"
          },
          "pipe": { "distribution": "Example" }
        }
        """;

    private const string Installed = $$"""
        [{ "Name": "example", "URI": "{{Address}}", "Identity": "/example/id_example", "IsMachine": false, "Default": true, "ReadWrite": true }]
        """;

    // The key is synthetic: 32 bytes of 0.
    private const string KnownHosts = "[server.example.invalid]:2222 ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\n";

    [UnixTheory]
    [InlineData(Installed, ToolExitCodes.Success, "engine-client: nothing to change\n")]
    [InlineData("[]", ToolExitCodes.Failed, $"engine-client: would add the Podman connection example to {Address}\n")]
    public async Task A_client_plan_compares_the_connection_and_only_lists(string connections, int exitCode, string output)
    {
        // Arrange
        using WorkstationHarness harness = new(Section, _ => new ProcessOutput(0, connections));
        harness.Write(".ssh/known_hosts", KnownHosts);

        // Act
        var run = await harness.Run("engine", "client", "plan");

        // Assert
        run.ExitCode.ShouldBe(exitCode, run.Error);
        run.Output.ShouldBe(output);
        harness.Commands.ShouldBe(["/example/podman system connection list --format json"]);
    }

    [UnixFact]
    public async Task A_client_apply_that_podman_refuses_exits_1()
    {
        // Arrange
        using WorkstationHarness harness = new(
            Section, static run => run.Arguments[2] == "list" ? new ProcessOutput(0, "[]") : new ProcessOutput(125, string.Empty, "Error: refused\n"));
        harness.Write(".ssh/known_hosts", KnownHosts);

        // Act
        var run = await harness.Run("engine", "client", "apply");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldContain("podman system connection add failed with exit code 125. Error: refused", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_client_whose_host_the_ssh_configuration_of_the_system_renames_exits_2_and_starts_nothing()
    {
        // Arrange
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, "[]"));
        harness.Write(".ssh/known_hosts", KnownHosts);
        harness.Write("etc/ssh/ssh_config", "Host *\n  HostName other.example.invalid\n");

        // Act
        var run = await harness.Run("engine", "client", "apply");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("etc/ssh/ssh_config sets a HostName that can count for server.example.invalid", StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task A_client_without_a_pinned_server_key_exits_2_and_starts_nothing(string command)
    {
        // Arrange
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, "[]"));

        // Act
        var run = await harness.Run("engine", "client", command);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain(".ssh/known_hosts has no key of [server.example.invalid]:2222", StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_server_without_podman_exits_2_and_changes_nothing()
    {
        // Arrange
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, "LoadState=not-found\nUnitFileState=\nActiveState=inactive\n"));

        // Act
        var run = await harness.Run("engine", "server", "apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "engine-server: The user manager has no podman.socket. Install Podman first.");
        harness.Commands.ShouldNotContain(static command => !command.Contains(" show ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_server_outside_linux_exits_2()
    {
        // Arrange
        // WHY: An identity file without a drive is not absolute on Windows, so the configuration would be refused before the platform.
        using WorkstationHarness harness = new(Section.Replace("/example/id_example", "~/id_example", StringComparison.Ordinal)) { IsWindows = true };

        // Act
        var run = await harness.Run("engine", "server", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command needs Linux.");
        harness.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pipe_outside_windows_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(PipeSection);

        // Act
        var run = await harness.Run("engine", "pipe", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command needs Windows.");
        harness.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task A_pipe_in_an_elevated_terminal_exits_2_and_starts_nothing(string command)
    {
        // Arrange
        using WorkstationHarness harness = new(PipeSection) { IsWindows = true, IsElevated = true };

        // Act
        var run = await harness.Run("engine", "pipe", command);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("engine-pipe: The helper of the pipe comes from PATH", StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }
}
