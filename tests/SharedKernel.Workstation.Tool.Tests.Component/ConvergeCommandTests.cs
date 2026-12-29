using System.Runtime.Versioning;
using SharedKernel.Packages;
using static SharedKernel.Workstation.Tool.Tests.Component.ConvergeScenario;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the options, the output, and the exit codes of <c>converge</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class ConvergeCommandTests
{
    private const string Elevate = "--allow-elevation";
    private const string Power = """ "acPower": { "standbySeconds": 0, "hibernateSeconds": 0, "markerKey": "SOFTWARE\\Example\\Marker" } """;

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_readme_lists_the_sections_in_the_order_of_the_command(bool isWindows)
    {
        // Arrange
        var readme = ToolReadme.Read();
        var documented = readme.Split("\n## Converge\n")[1].Split("\n## ")[0].Split('\n')
            .Where(static line => line.Length > 2 && line[0] == '|' && char.IsAsciiDigit(line[2]))
            .Select(static line => line.Split('|'))
            .Where(cells => cells[5].Trim() == "Every system"
                || cells[5].Contains(isWindows ? "Windows" : "Linux", StringComparison.Ordinal)
                || (!isWindows && cells[5].Contains("WSL", StringComparison.Ordinal)))
            .Select(static cells => cells[2].Trim().Trim('`'));
        using ConvergeScenario host = new();
        host.Harness.Write(WorkstationConfiguration.RelativePath, readme.Split("```json\n")[1].Split("```")[0]);
        host.Harness.Write(ExternalsConfiguration.RelativePath, """{ "version": 1 }""");
        host.Harness.Write(PackagesConfiguration.RelativePath, """{ "version": 1, "packages": {} }""");
        _ = new EncryptedDocuments(host.Harness);
        host.Harness.Write("proc/sys/kernel/osrelease", "6.6.0-microsoft-standard-WSL2\n");
        host.Harness.IsWindows = isWindows;

        // Act
        var run = await host.Plan(Elevate, "--distribution", "Example", "--device", "example-desk");

        // Assert
        Outcomes(run).Select(static outcome => outcome.Split(':')[0]).ShouldBe(documented);
        run.Error.ShouldNotContain("--distribution", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task An_apply_prints_its_changes_and_exits_0()
    {
        // Arrange
        using ConvergeScenario host = new(Dconf, Ufw, HomeFiles);

        // Act
        var apply = await host.Apply(Elevate);
        var plan = await host.Plan(Elevate);

        // Assert
        apply.ShouldSucceedQuietly();
        apply.Output.ShouldStartWith("home-files: create new/tool.conf\n", StringComparison.Ordinal);
        Outcomes(apply).ShouldBe(["home-files: applied", "ufw: applied", "dconf: applied"]);
        plan.ShouldSucceedQuietly();
        Outcomes(plan).ShouldBe(["home-files: matches", "ufw: matches", "dconf: matches"]);
    }

    [LinuxFact]
    public async Task Only_home_files_come_from_the_named_assets_directory()
    {
        // Arrange
        using ConvergeScenario host = new(
            """ "homeFiles": { "files": [{ "source": "home.conf", "target": "new/tool.conf", "kind": "managed" }] } """,
            """ "systemFiles": { "files": [{ "source": "system.conf", "target": "/etc/dconf/db/example.d/50-example" }] } """,
            """ "sshListener": { "port": 2222, "account": "example", "hardening": "hardening.conf" } """);
        host.Harness.Write("assets/home.conf", "example");
        host.Harness.Write("hardening.conf", "PermitRootLogin no\n");
        host.Harness.Write("run/systemd/system/example", string.Empty);
        host.Harness.Write("system.conf", "example");

        // Act
        var run = await host.Plan("--assets", "assets");

        // Assert
        Outcomes(run).ShouldBe(["home-files: differs", "system-files: differs", "ssh-listener: differs"], run.Error);
    }

    [Fact]
    public async Task An_apply_installs_the_home_file_of_the_named_assets_directory()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles);
        host.Harness.Write("assets/tool.conf", "assets");

        // Act
        var run = await host.Apply("--assets", "assets");

        // Assert
        Outcomes(run).ShouldBe(["home-files: applied"], run.Error);
        var content = await File.ReadAllTextAsync(host.HomeFile, TestContext.Current.CancellationToken);
        content.ShouldBe("assets");
    }

    [Fact]
    public async Task A_plan_prints_what_differs_and_exits_1()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles);

        // Act
        var run = await host.Plan();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldBe("home-files: would create new/tool.conf\nconverge: home-files: differs\n");
        host.HomeFile.ShouldNotExistAsFile();
    }

    [Fact]
    public async Task Settings_without_a_section_to_run_say_so()
    {
        // Arrange
        using ConvergeScenario host = new();

        // Act
        var run = await host.Plan();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe("converge: no section to run\n");
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    [SupportedOSPlatform("linux")]
    public async Task An_untrusted_settings_file_stops_before_any_observation(string mode)
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Ufw);
        File.SetUnixFileMode(
            Path.Join(host.Harness.Root, WorkstationConfiguration.RelativePath), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherWrite);

        // Act
        var run = await host.Harness.Run("converge", mode, Elevate);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-workstation.json decides which programs run");
        run.Output.ShouldBe(string.Empty);
        host.Harness.Commands.ShouldBeEmpty();
        host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxTheory]
    [InlineData("plan", "ufw: only root can read the state of ufw. Add --allow-elevation to allow sudo.")]
    [InlineData("apply", "ufw: ufw changes the host as root. Add --allow-elevation to allow sudo.")]
    public async Task A_section_of_root_exits_2_without_allow_elevation(string mode, string reason)
    {
        // Arrange
        using ConvergeScenario host = new(Ufw);

        // Act
        var run = await host.Harness.Run("converge", mode);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, reason);
        run.Output.ShouldBe("converge: ufw: blocked\n");
    }

    [LinuxTheory]
    [InlineData("plan", false)]
    [InlineData("apply", false)]
    [InlineData("apply", true)]
    public async Task Credentials_that_stay_cached_exit_2_with_what_to_do(string mode, bool isCanceled)
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        using ConvergeScenario host = new(Ufw) { Forgotten = new ProcessOutput(1, string.Empty, "sudo: broken") };
        host.Changing = _ =>
        {
            if (isCanceled)
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }
        };

        // Act
        var run = await host.Harness.Run(cancellation.Token, "converge", mode, Elevate);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "sudo failed with exit code 1. sudo: broken The credentials of sudo can still be cached. Run sudo -k.");
    }

    [LinuxFact]
    public async Task A_failed_change_exits_1()
    {
        // Arrange
        using ConvergeScenario host = new(Dconf) { Fails = static _ => true };

        // Act
        var run = await host.Apply();

        // Assert
        run.ShouldFail(ToolExitCodes.Failed, "dconf: could not ");
        Outcomes(run).ShouldBe(["dconf: failed"]);
    }

    [LinuxFact]
    public async Task A_failed_verify_pass_exits_1_and_names_the_sections()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Dconf);
        host.Changing = _ => File.Delete(host.HomeFile);

        // Act
        var run = await host.Apply();

        // Assert
        run.ShouldFail(ToolExitCodes.Failed, "home-files: still needs to create new/tool.conf\nconverge: the check after the apply found differences in home-files\n");
        Outcomes(run).ShouldBe(["home-files: changed again", "dconf: applied"]);
    }

    [LinuxFact]
    public async Task A_verify_pass_that_is_blocked_prints_why()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Dconf);
        host.Changing = _ => File.Delete(Path.Join(host.Harness.Root, "tool.conf"));

        // Act
        var run = await host.Apply();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "converge: the check after the apply found differences in home-files\n");
        run.Error.ShouldStartWith("home-files: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_section_that_does_not_run_is_named_and_does_not_change_the_exit_code()
    {
        // Arrange
        using ConvergeScenario host = new(Power, """ "sshClient": { "fragment": "example.conf", "knownHosts": "example_hosts" } """);

        // Act
        var run = await host.Apply();

        // Assert
        run.ShouldSucceed();
        run.Error.ShouldBe(
            "power: not run by converge, because it needs Windows\nssh-client: not run by converge, because it needs a decrypted document\n");
    }

    [Theory]
    [InlineData(false, ToolExitCodes.NoResult, "refused")]
    [InlineData(true, ToolExitCodes.Success, "applied")]
    public async Task A_section_of_windows_exits_0_only_in_an_elevated_process(bool isElevated, int exitCode, string outcome)
    {
        // Arrange
        FakePowerStore store = new();
        using ConvergeScenario host = new(Power);
        host.Harness.IsWindows = true;
        host.Harness.IsElevated = isElevated;
        host.Harness.PowerStore = store;

        // Act
        var run = await host.Apply(Elevate);

        // Assert
        run.ExitCode.ShouldBe(exitCode, run.Error);
        Outcomes(run).ShouldBe([$"power: {outcome}"]);
        store.IsActivated.ShouldBe(isElevated);
    }

    [Theory]
    [InlineData("converge")]
    [InlineData("converge plan --assets=")]
    [InlineData("converge apply --force")]
    [InlineData("converge plan --distribution=")]
    [InlineData("converge plan --secrets-root=")]
    [InlineData("converge plan --device=")]
    [InlineData("converge plan --identity /example/identity.txt")]
    public async Task An_incomplete_or_unknown_command_line_exits_1_and_runs_nothing(string commandLine)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(commandLine);
        using ConvergeScenario host = new(HomeFiles);

        // Act
        var run = await host.Harness.Run(commandLine.Split(' '));

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldNotBeEmpty();
        host.HomeFile.ShouldNotExistAsFile();
    }
}
