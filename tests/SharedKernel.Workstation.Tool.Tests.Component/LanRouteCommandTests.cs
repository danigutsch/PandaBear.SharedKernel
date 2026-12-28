using System.Runtime.Versioning;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests what <c>lan-route</c> prints, how it exits, and when it uses <c>sudo</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("linux")]
public sealed class LanRouteCommandTests
{
    private const string Change = "keep the local network on the link of wlan0 with a routing rule of the priority 5000";
    private readonly LanRouteHost _host = new();

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_plan_reads_as_the_account_and_exits_1_for_a_difference(bool allowElevation)
    {
        // Arrange
        using var harness = WorkstationHarness.WithLanRoute(_host);
        string[] options = allowElevation ? ["--allow-elevation"] : [];

        // Act
        var run = await harness.Run(["lan-route", "plan", .. options]);

        // Assert
        (run.ExitCode, run.Output, run.Error).ShouldBe((ToolExitCodes.Failed, $"lan-route: would {Change}\n", string.Empty));
        harness.Commands.ShouldNotContain(static command => command.Contains("sudo", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task An_apply_changes_the_connection_through_sudo_and_ends_with_sudo_k()
    {
        // Arrange
        using var harness = WorkstationHarness.WithLanRoute(_host);

        // Act
        var first = await harness.Run("lan-route", "apply", "--allow-elevation");
        var elevated = harness.Commands.Where(static command => command.StartsWith("/usr/bin/sudo", StringComparison.Ordinal)).ToArray();
        var second = await harness.Run("lan-route", "apply", "--allow-elevation");

        // Assert
        first.ShouldSucceed();
        first.Output.ShouldBe($"lan-route: {Change}\n");
        const string prefix = "/usr/bin/sudo -- /usr/bin/env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin LC_ALL=C /usr/bin/nmcli";
        elevated.ShouldBe(
        [
            $"{prefix} connection modify uuid {LanRouteHost.Profile} +ipv4.routing-rules {LanRouteHost.Given}",
            $"{prefix} device reapply wlan0",
            "/usr/bin/sudo -k",
        ]);
        second.ShouldSucceed();
        second.Output.ShouldBe("lan-route: nothing to change\n");
        _host.Changes.ShouldBe(["modify", "reapply"]);
    }

    [LinuxFact]
    public async Task An_apply_without_allow_elevation_starts_no_program()
    {
        // Arrange
        using var harness = WorkstationHarness.WithLanRoute(_host);

        // Act
        var run = await harness.Run("lan-route", "apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "lan-route changes the host as root. Add --allow-elevation to allow sudo.");
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_apply_that_did_not_persist_exits_1()
    {
        // Arrange
        using var harness = WorkstationHarness.WithLanRoute(_host);
        _host.Reapplying = static () => { };

        // Act
        var run = await harness.Run("lan-route", "apply", "--allow-elevation");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldContain("NetworkManager did not keep the rule", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Another_rule_at_the_priority_exits_2()
    {
        // Arrange
        using var harness = WorkstationHarness.WithLanRoute(_host);
        _host.SavedRules = "priority 5000 to 10.99.0.0/24 table 254";

        // Act
        var run = await harness.Run("lan-route", "apply", "--allow-elevation");

        // Assert
        run.ShouldFail(
            ToolExitCodes.NoResult,
            "lan-route: The connection of wlan0 stores another routing rule with the priority 5000, which was kept. Remove it, or declare another priority.");
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply", "--allow-elevation")]
    public async Task A_saved_rule_without_the_limit_exits_2(params string[] command)
    {
        // Arrange
        using var harness = WorkstationHarness.WithLanRoute(_host);
        _host.SavedRules = LanRouteHost.SavedWithoutLimit;

        // Act
        var run = await harness.Run(["lan-route", .. command]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain($"sudo nmcli connection modify uuid {LanRouteHost.Profile} -ipv4.routing-rules", StringComparison.Ordinal);
        run.Error.ShouldNotContain(LanRouteHost.Prefix, StringComparison.Ordinal);
        _host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_refused_rule_exits_1()
    {
        // Arrange
        using var harness = WorkstationHarness.WithLanRoute(_host);
        _host.Refusal = new ProcessOutput(2, string.Empty, "Error: failed to modify ipv4.routing-rules: unsupported key");

        // Act
        var run = await harness.Run("lan-route", "apply", "--allow-elevation");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldContain("nmcli connection modify failed with exit code 2.", StringComparison.Ordinal);
        _host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_host_without_network_manager_exits_0_with_a_note()
    {
        // Arrange
        using var harness = WorkstationHarness.WithLanRoute(_host);
        File.Delete(Path.Join(harness.Root, "usr/bin/nmcli"));

        // Act
        var run = await harness.Run("lan-route", "apply", "--allow-elevation");

        // Assert
        (run.ExitCode, run.Output).ShouldBe((ToolExitCodes.Success, "lan-route: nothing to change\n"));
        run.Error.ShouldBe("lan-route: note: /usr/bin/nmcli does not exist, so nothing keeps the local network on the link of wlan0.\n");
    }
}
