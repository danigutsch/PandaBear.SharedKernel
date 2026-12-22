using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the order of a delivery: the check first, a failed check blocks everything, one restart loads the staged settings, the trial is confirmed and everything is read again.</summary>
public sealed class HomeAssistantConfigApplyTests
{
    [Fact]
    public async Task Apply_stages_the_settings_waits_for_the_restart_confirms_the_trial_and_reads_everything_again()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();

        // Act
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("staged: http-settings", StringComparison.Ordinal);
        result.Output.ShouldContain("restarted: Home Assistant answers again", StringComparison.Ordinal);
        result.Output.ShouldContain("confirmed: http-settings", StringComparison.Ordinal);
        result.Output.ShouldContain("Configuration verified.", StringComparison.Ordinal);

        var core = f.Appliance.Core;
        core.Pending.ShouldBeNull();
        core.Stable["use_x_forwarded_for"]!.GetValue<bool>().ShouldBeTrue();
        core.Stable["server_port"]!.GetValue<int>().ShouldBe(8123);
        var staged = core.Staged.ShouldHaveSingleItem();
        staged.ContainsKey("created_at").ShouldBeFalse();
        staged.ContainsKey("error").ShouldBeFalse();
        staged["ssl_profile"]!.GetValue<string>().ShouldBe("modern");
        core.RestartCalls.ShouldBe(0);
        f.Appliance.Commands.Where(static c => c is "http/config/configure" or "http/config/promote").ToArray().ShouldBe(["http/config/configure", "http/config/promote"]);
        f.Appliance.Commands.IndexOf("http/config/configure").ShouldBeGreaterThan(-1);
        f.Appliance.Requests.IndexOf("POST /api/config/core/check_config").ShouldBe(f.Appliance.Requests.FindIndex(static r => r.StartsWith("POST /api/config", StringComparison.Ordinal)));

        var again = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));
        again.ShouldNotLeakSecrets();
        again.ShouldHaveRevokedEveryGrant();
        again.ExitCode.ShouldBe(0, again.Output);
        again.Output.ShouldContain("No changes.", StringComparison.Ordinal);
        core.Staged.Count.ShouldBe(1);
        var verified = await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f));
        verified.ShouldNotLeakSecrets();
        verified.ShouldHaveRevokedEveryGrant();
        verified.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_failed_check_blocks_the_delivery_before_anything_is_staged_or_restarted()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        f.Appliance.Core.ConfigurationValid = false;

        // Act
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Nothing was changed: Home Assistant reports an invalid configuration.", StringComparison.Ordinal);
        f.Appliance.Core.ShouldHaveStagedNothingAndNotRestarted();
        f.Appliance.Commands.ShouldNotContain("http/config/configure");

        // WHY: Not even a requested restart gets past an appliance that rejects what it holds.
        var restart = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f), false, "--restart");
        restart.ShouldNotLeakSecrets();
        restart.ShouldHaveRevokedEveryGrant();
        restart.ExitCode.ShouldBe(2);
        f.Appliance.Core.RestartCalls.ShouldBe(0);
    }

    [Fact]
    public async Task A_wrong_or_missing_credential_changes_nothing_and_the_retry_succeeds()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        f.Secrets["ADMIN_CREDENTIAL"] = "synthetic-wrong";

        // Act, Assert
        var wrongPassword = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));
        wrongPassword.ShouldNotLeakSecrets();
        wrongPassword.ShouldHaveRevokedEveryGrant();
        wrongPassword.ExitCode.ShouldBe(2);
        f.Secrets.Remove("OWNER_CREDENTIAL");
        var withoutOwner = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));
        withoutOwner.ShouldNotLeakSecrets();
        withoutOwner.ShouldHaveRevokedEveryGrant();
        withoutOwner.ExitCode.ShouldBe(2);
        f.Appliance.Core.Staged.ShouldBeEmpty();
        f.Appliance.Commands.ShouldNotContain("http/config/configure");

        f.Secrets["ADMIN_CREDENTIAL"] = FakeHomeAssistant.AdministratorPassword;
        var applied = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));
        applied.ShouldNotLeakSecrets();
        applied.ShouldHaveRevokedEveryGrant();
        applied.ExitCode.ShouldBe(0);
        f.Appliance.Core.Staged.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_delivery_that_is_in_step_does_not_restart_and_a_published_name_that_disagrees_does()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var core = f.Appliance.Core;
        core.Stable = JsonNode.Parse("""{"server_port":8123,"use_x_forwarded_for":true,"trusted_proxies":["192.0.2.34/32"],"created_at":"x","error":null,"error_message":null}""")!.AsObject();
        core.Active = new JsonObject { ["server_port"] = 8123 };

        // Act
        var plan = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f));

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldHaveRevokedEveryGrant();
        plan.Output.ReplaceLineEndings("\n").ShouldBe("pending: ingress\ningress: untrusted (400)\n1 change(s) pending.\n");
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        core.RestartCalls.ShouldBe(1);
        core.Staged.ShouldBeEmpty();

        var settled = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));
        settled.ShouldNotLeakSecrets();
        settled.ShouldHaveRevokedEveryGrant();
        settled.ExitCode.ShouldBe(0, settled.Output);
        core.RestartCalls.ShouldBe(1);
    }

    [Fact]
    public async Task The_restart_option_restarts_an_appliance_that_is_in_step_because_the_file_was_delivered_another_way()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        await HomeAssistantConfigSetup.Files(f);
        var applied = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));

        // Assert
        applied.ShouldNotLeakSecrets();
        applied.ShouldHaveRevokedEveryGrant();
        applied.ExitCode.ShouldBe(0);
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f, ingress: false), false, "--restart");
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("restarted: Home Assistant answers again", StringComparison.Ordinal);
        f.Appliance.Core.RestartCalls.ShouldBe(1);
    }

    [Fact]
    public async Task An_appliance_that_never_stops_answering_did_not_restart_and_the_run_fails()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture { Polling = new(TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(300)) };
        await HomeAssistantConfigSetup.Files(f);
        HomeAssistantConfigSetup.InStep(f.Appliance.Core);
        f.Appliance.Core.RestartIgnored = true;

        // Act
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f), false, "--restart");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("never stopped answering", StringComparison.Ordinal);
        f.Appliance.Core.RestartCalls.ShouldBe(1);
    }

    [Fact]
    public async Task An_appliance_that_stays_down_after_the_restart_fails_the_run()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture { Polling = new(TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(300)) };
        await HomeAssistantConfigSetup.Files(f);
        HomeAssistantConfigSetup.InStep(f.Appliance.Core);
        f.Appliance.Core.DownProbes = int.MaxValue;

        // Act
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f, ingress: false), false, "--restart");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_refused_restart_service_fails_the_run()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        HomeAssistantConfigSetup.InStep(f.Appliance.Core);
        f.Appliance.Replacements["POST /api/services/homeassistant/restart"] = (500, "{}");

        // Act
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f), false, "--restart");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("refused to restart", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_staged_trial_that_already_carries_the_settings_is_only_confirmed()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var core = f.Appliance.Core;
        core.Pending = JsonNode.Parse("""{"server_port":8123,"use_x_forwarded_for":true,"trusted_proxies":["192.0.2.34/32"],"created_at":"x","error":null,"error_message":null}""")!.AsObject();
        core.Active = core.Pending.DeepClone().AsObject();

        // Act, Assert
        var verified = await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f));
        verified.ShouldNotLeakSecrets();
        verified.ShouldHaveRevokedEveryGrant();
        verified.Output.ShouldContain("pending: promote-http", StringComparison.Ordinal);
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        core.Staged.ShouldBeEmpty();
        core.RestartCalls.ShouldBe(0);
        core.Pending.ShouldBeNull();
        core.Stable["use_x_forwarded_for"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task A_confirmation_that_changes_nothing_is_caught_by_the_independent_readback()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        f.Appliance.Core.PromoteIgnored = true;

        // Act
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Independent configuration readback did not confirm the change.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_configuration_file_that_is_not_in_the_supplied_copy_blocks_the_delivery_and_one_that_is_lets_it_proceed()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var declaration = HomeAssistantConfigSetup.Declaration(f);
        var stale = await HomeAssistantConfigSetup.Appliance(f, HomeAssistantConfigSetup.Stock);

        // Act
        var blocked = await f.Run("config", "apply", declaration, false, "--appliance-configuration", stale);

        // Assert
        blocked.ShouldNotLeakSecrets();
        blocked.ShouldHaveRevokedEveryGrant();
        blocked.ExitCode.ShouldBe(2);
        blocked.Output.ShouldContain("this tool cannot write that file", StringComparison.Ordinal);
        f.Appliance.Core.ShouldHaveStagedNothingAndNotRestarted();

        var staged = f.Scratch("staged.yaml");
        var stagedRun = await f.Run("config", "stage", declaration, false, "--output", staged, "--http-settings-output", f.Scratch("http.json"));
        stagedRun.ShouldNotLeakSecrets();
        stagedRun.ShouldHaveRevokedEveryGrant();
        stagedRun.ExitCode.ShouldBe(0);
        var proceeds = await f.Run("config", "apply", declaration, false, "--appliance-configuration", staged);
        proceeds.ShouldNotLeakSecrets();
        proceeds.ShouldHaveRevokedEveryGrant();
        proceeds.ExitCode.ShouldBe(0, proceeds.Output);
        f.Appliance.Core.Staged.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_refused_configure_command_changes_nothing()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        f.Appliance.Refused.Add("http/config/configure");

        // Act
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        f.Appliance.Core.Pending.ShouldBeNull();
        f.Appliance.Core.RestartCalls.ShouldBe(0);
    }
}
