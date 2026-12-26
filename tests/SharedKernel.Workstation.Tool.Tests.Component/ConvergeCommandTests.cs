using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tool.Tests.Component.ConvergeScenario;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests that <c>converge</c> runs the declared sections in order, and how it ends.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class ConvergeCommandTests
{
    private const string Elevate = "--allow-elevation";
    private const string Forget = "/usr/bin/sudo -k";
    private const string Listener = """ "sshListener": { "port": 2222, "account": "example", "hardening": "hardening.conf" } """;
    private const string Wsl = """ "wsl": { "conf": { "boot": { "systemd": "true" } } } """;
    private const string Power = """ "acPower": { "standbySeconds": 0, "hibernateSeconds": 0, "markerKey": "SOFTWARE\\Example\\Marker" } """;

    private static readonly string[] LinuxOrder =
    [
        "home-files", "wsl-conf", "wsl-journal", "account", "system-files", "systemd-dropins", "marker-files", "cpu-packages",
        "ufw", "ssh-listener", "libvirt-network", "dconf", "units", "engine-server", "engine-client",
    ];

    private static readonly string[] WindowsOrder = ["home-files", "engine-client", "power", "hyperv-firewall"];

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sections_run_in_the_documented_order(bool isWindows)
    {
        // Arrange
        var everySection = ToolReadme.Read().Split("```json\n")[1].Split("```")[0];
        using ConvergeScenario host = new();
        host.Harness.Write(WorkstationConfiguration.RelativePath, everySection);
        host.Harness.IsWindows = isWindows;

        // Act
        var run = await host.Plan(Elevate, "--distribution", "Example");

        // Assert
        Outcomes(run).Select(static outcome => outcome.Split(':')[0]).ShouldBe(isWindows ? WindowsOrder : LinuxOrder);
    }

    [Fact]
    public void The_readme_lists_the_sections_in_the_order_of_the_command()
    {
        // Arrange
        var section = ToolReadme.Read().Split("\n## Converge\n")[1].Split("\n## ")[0];

        // Act
        var steps = section.Split('\n')
            .Where(static line => line.Length > 2 && line[0] == '|' && char.IsAsciiDigit(line[2]))
            .Select(static line => line.Split('|')[2].Trim().Trim('`'))
            .ToArray();

        // Assert
        steps.ShouldBe([.. LinuxOrder, "power", "hyperv-firewall"]);
    }

    [LinuxFact]
    public async Task An_apply_changes_the_host_in_order_and_ends_clean()
    {
        // Arrange
        using ConvergeScenario host = new(UserUnits, Dconf, Ufw, Account, HomeFiles);

        // Act
        var apply = await host.Apply(Elevate);
        var plan = await host.Plan(Elevate);

        // Assert
        apply.ShouldSucceedQuietly();
        host.HomeFile.ShouldExistAsFile();
        host.Changes.ShouldBe(["usermod", "ufw", "dconf", "systemctl"]);
        Outcomes(apply).ShouldBe(["home-files: applied", "account: applied", "ufw: applied", "dconf: applied", "units: applied"]);
        plan.ShouldSucceedQuietly();
        Outcomes(plan).ShouldBe(["home-files: matches", "account: matches", "ufw: matches", "dconf: matches", "units: matches"]);
    }

    [Fact]
    public async Task A_section_that_is_not_declared_does_not_run()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles);

        // Act
        var run = await host.Apply();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe("home-files: create new/tool.conf\nconverge: home-files: applied\n");
        host.Harness.Commands.ShouldBeEmpty();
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
        using ConvergeScenario host = new(HomeFiles, Account, Ufw);
        File.SetUnixFileMode(
            Path.Join(host.Harness.Root, WorkstationConfiguration.RelativePath), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupWrite);

        // Act
        var run = await host.Harness.Run("converge", mode, Elevate);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-workstation.json decides which programs run");
        run.Output.ShouldBe(string.Empty);
        host.Harness.Commands.ShouldBeEmpty();
        host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task A_plan_changes_nothing()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Account, Ufw, Dconf, UserUnits);

        // Act
        var run = await host.Plan(Elevate);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        Outcomes(run).ShouldBe(["home-files: differs", "account: differs", "ufw: differs", "dconf: differs", "units: differs"]);
        host.Changes.ShouldBeEmpty();
        host.HomeFile.ShouldNotExistAsFile();
        host.Harness.Commands.Where(static command => command.StartsWith("/usr/bin/sudo", StringComparison.Ordinal) && command != Forget)
            .ShouldAllSatisfy(static command => command.ShouldStartWith("/usr/bin/sudo -n -- ", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task A_plan_without_allow_elevation_reads_as_the_account_and_refuses_what_only_root_can_read()
    {
        // Arrange
        using ConvergeScenario host = new(Account, Ufw);

        // Act
        var run = await host.Plan();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "ufw: only root can read the state of ufw. Add --allow-elevation to allow sudo.");
        run.Output.ShouldBe("account: would add example to the group render\nconverge: account: differs\nconverge: ufw: blocked\n");
        host.Harness.Commands.ShouldNotContain(static command => command.Contains("sudo", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task An_elevated_section_is_refused_without_allow_elevation()
    {
        // Arrange
        using ConvergeScenario host = new(Account, Dconf);

        // Act
        var run = await host.Apply();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "account: account changes the host as root. Add --allow-elevation to allow sudo.");
        host.Changes.ShouldBe(["dconf"]);
        host.Harness.Commands.ShouldNotContain(static command => command.Contains("sudo", StringComparison.Ordinal));
    }

    [LinuxTheory]
    [InlineData("success")]
    [InlineData("failure")]
    [InlineData("cancellation")]
    public async Task Sudo_forgets_its_credentials_on_success_failure_and_cancellation(string end)
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        using ConvergeScenario host = new(Ufw);
        host.Fails = _ => end == "failure";
        host.Changing = _ =>
        {
            if (end == "cancellation")
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }
        };

        // Act
        var exception = await Record.ExceptionAsync(async () => await host.Harness.Run(cancellation.Token, "converge", "apply", Elevate));

        // Assert
        var isCanceled = exception is OperationCanceledException;
        isCanceled.ShouldBe(end == "cancellation", exception?.ToString() ?? "The run ended without an exception.");
        host.Harness.Commands[^1].ShouldBe(Forget);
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
    public async Task Sudo_has_no_credentials_while_a_program_of_the_account_runs()
    {
        // Arrange
        using ConvergeScenario host = new(Ufw, EngineClient);
        host.Harness.Write(".ssh/known_hosts", $"server.example.invalid ssh-ed25519 {SyntheticSshKey.Create()}\n");

        // Act
        var run = await host.Apply(Elevate);

        // Assert
        run.ShouldSucceedQuietly();
        var sudoBeforePodman = host.Harness.Commands
            .TakeWhile(static command => !command.StartsWith("/example/podman", StringComparison.Ordinal))
            .Last(static command => command.StartsWith("/usr/bin/sudo", StringComparison.Ordinal));
        sudoBeforePodman.ShouldBe(Forget);
    }

    [LinuxFact]
    public async Task A_failed_section_blocks_its_dependants_and_nothing_else()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Account, Ufw, Dconf, UserUnits, Wsl, Listener);
        File.Delete(Path.Join(host.Harness.Root, "tool.conf"));
        host.Fails = static program => program == "usermod";

        // Act
        var run = await host.Apply(Elevate);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "units: Requires 'home-files', which did not end satisfied.");
        run.Error.ShouldContain("ssh-listener: Requires 'wsl-conf', which did not end satisfied.", StringComparison.Ordinal);
        run.Error.ShouldContain("account: could not add example to the group render", StringComparison.Ordinal);
        host.Changes.ShouldBe(["ufw", "dconf"]);
        Outcomes(run).ShouldBe(
            ["home-files: blocked", "wsl-conf: blocked", "account: failed", "ufw: applied", "ssh-listener: blocked", "dconf: applied", "units: blocked"]);
    }

    [LinuxFact]
    public async Task A_failed_change_exits_1()
    {
        // Arrange
        using ConvergeScenario host = new(Account) { Fails = static _ => true };

        // Act
        var run = await host.Apply(Elevate);

        // Assert
        run.ShouldFail(ToolExitCodes.Failed, "account: could not add example to the group render");
    }

    [LinuxFact]
    public async Task A_change_undone_by_a_later_section_fails_the_verify_pass()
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

    [Theory]
    [InlineData("plan", ToolExitCodes.Failed)]
    [InlineData("apply", ToolExitCodes.Success)]
    public async Task A_document_section_is_named_and_not_run(string mode, int exitCode)
    {
        // Arrange
        using ConvergeScenario host = new(
            HomeFiles,
            """ "privateFiles": { "receipt": ".local/state/receipt.json", "files": [{ "target": "token", "format": "raw", "member": "token" }] } """,
            """ "sshClient": { "fragment": "example.conf", "knownHosts": "example_hosts" } """,
            """ "authorizedKeys": { "marker": "# Example v1", "recovery": ".example-recovery" } """);

        // Act
        var run = await host.Harness.Run("converge", mode);

        // Assert
        run.ExitCode.ShouldBe(exitCode);
        run.Error.ShouldBe(
            "private-files: not run by converge, because it needs a decrypted document\n"
            + "ssh-client: not run by converge, because it needs a decrypted document\n"
            + "authorized-keys: not run by converge, because it needs a decrypted document\n");
        Outcomes(run).ShouldBe([mode == "plan" ? "home-files: differs" : "home-files: applied"]);
    }

    [Fact]
    public async Task A_section_for_another_system_is_named_and_not_run()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Power);

        // Act
        var run = await host.Apply();

        // Assert
        run.ShouldSucceed();
        run.Error.ShouldBe("power: not run by converge, because it needs Windows\n");
    }

    [Theory]
    [InlineData(false, ToolExitCodes.NoResult, "refused")]
    [InlineData(true, ToolExitCodes.Success, "applied")]
    public async Task A_section_of_windows_changes_only_in_an_elevated_process(bool isElevated, int exitCode, string outcome)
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

    [Fact]
    public async Task Hyperv_rules_without_a_distribution_are_blocked()
    {
        // Arrange
        using ConvergeScenario host = new("""
            "hyperVFirewall": {
              "vmCreatorId": "aaaaaaaa-1111-2222-3333-444444444444", "remoteAddresses": ["198.51.100.0/24"],
              "rules": [{ "name": "example-web", "displayName": "Example web", "protocol": "TCP", "port": "8443" }],
              "localAddressCommand": ["/example/overlay"]
            }
            """);
        host.Harness.IsWindows = true;

        // Act
        var run = await host.Plan();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "hyperv-firewall: The rules are for one WSL distribution. Name it with --distribution.");
        host.Harness.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("converge")]
    [InlineData("converge plan --assets files")]
    [InlineData("converge apply --force")]
    [InlineData("converge plan --distribution=")]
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
