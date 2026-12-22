namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the appliance's own check and the read-only verbs report what is wrong without changing anything and without echoing the appliance's text.</summary>
public sealed class HomeAssistantConfigCheckTests
{
    [Fact]
    public async Task A_valid_configuration_passes_the_check_and_an_invalid_one_fails_it_without_echoing_why()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var valid = await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f));

        // Assert
        valid.ShouldNotLeakSecrets();
        valid.ShouldHaveRevokedEveryGrant();
        valid.ExitCode.ShouldBe(0, valid.Output);
        valid.Output.ShouldContain("Configuration valid.", StringComparison.Ordinal);

        f.Appliance.Core.ConfigurationValid = false;
        var invalid = await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f));
        invalid.ShouldNotLeakSecrets();
        invalid.ShouldHaveRevokedEveryGrant();
        invalid.ExitCode.ShouldBe(1);
        invalid.Output.ShouldContain("invalid: configuration", StringComparison.Ordinal);
        invalid.Output.ShouldNotContain("upstream", StringComparison.Ordinal);
        f.Appliance.Core.RestartCalls.ShouldBe(0);
    }

    [Fact]
    public async Task A_check_with_a_wrong_or_missing_credential_changes_nothing_and_reads_nothing()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Secrets["ADMIN_CREDENTIAL"] = "synthetic-wrong";

        // Act, Assert
        var firstCheck = await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f));
        firstCheck.ShouldNotLeakSecrets();
        firstCheck.ShouldHaveRevokedEveryGrant();
        firstCheck.ExitCode.ShouldBe(2);
        f.Secrets.Remove("ADMIN_CREDENTIAL");
        f.Appliance.Requests.Clear();
        var secondCheck = await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f));
        secondCheck.ShouldNotLeakSecrets();
        secondCheck.ShouldHaveRevokedEveryGrant();
        secondCheck.ExitCode.ShouldBe(2);
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unrecognised_check_answer_is_a_failure_and_not_a_pass()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Replacements["POST /api/config/core/check_config"] = (200, """{"result":"maybe"}""");

        // Act, Assert
        var firstCheck = await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f));
        firstCheck.ShouldNotLeakSecrets();
        firstCheck.ShouldHaveRevokedEveryGrant();
        firstCheck.ExitCode.ShouldBe(2);
        f.Appliance.Replacements["POST /api/config/core/check_config"] = (200, "{}");
        var secondCheck = await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f));
        secondCheck.ShouldNotLeakSecrets();
        secondCheck.ShouldHaveRevokedEveryGrant();
        secondCheck.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task Plan_names_each_pending_item_and_changes_nothing_and_verify_fails_on_the_same_drift()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();

        // Act
        var plan = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f));

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldHaveRevokedEveryGrant();
        plan.ExitCode.ShouldBe(0, plan.Output);
        plan.Output.ReplaceLineEndings("\n").ShouldBe("pending: http-settings\npending: ingress\ningress: untrusted (400)\n2 change(s) pending.\n");
        var verification = await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f));
        verification.ShouldNotLeakSecrets();
        verification.ShouldHaveRevokedEveryGrant();
        verification.ExitCode.ShouldBe(1);
        f.Appliance.Core.ShouldHaveStagedNothingAndNotRestarted();
        f.Appliance.Commands.ShouldNotContain("http/config/configure");
        f.Appliance.Commands.ShouldNotContain("http/config/promote");
    }

    [Fact]
    public async Task Verify_fails_on_an_invalid_configuration_even_when_everything_else_is_in_step()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        await HomeAssistantConfigSetup.Files(f);

        // Assert
        var applied = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));
        applied.ShouldNotLeakSecrets();
        applied.ShouldHaveRevokedEveryGrant();
        applied.ExitCode.ShouldBe(0);
        var verification = await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f));
        verification.ShouldNotLeakSecrets();
        verification.ShouldHaveRevokedEveryGrant();
        verification.ExitCode.ShouldBe(0);
        f.Appliance.Core.ConfigurationValid = false;
        var verify = await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f));
        verify.ShouldNotLeakSecrets();
        verify.ShouldHaveRevokedEveryGrant();
        verify.ExitCode.ShouldBe(1);
        verify.Output.ShouldContain("invalid: configuration", StringComparison.Ordinal);
        verify.Output.ShouldContain("pending", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_supplied_configuration_file_that_lacks_the_region_is_reported_and_one_that_has_it_is_in_step()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var declaration = HomeAssistantConfigSetup.Declaration(f);
        var stale = await HomeAssistantConfigSetup.Appliance(f, HomeAssistantConfigSetup.Stock);

        // Act
        var plan = await f.Run("config", "plan", declaration, false, "--appliance-configuration", stale);

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldHaveRevokedEveryGrant();
        plan.Output.ShouldContain("pending: configuration.yaml", StringComparison.Ordinal);

        var staged = f.Scratch("staged.yaml");
        var stageRun = await f.Run("config", "stage", declaration, false, "--output", staged, "--http-settings-output", f.Scratch("http.json"));
        stageRun.ShouldNotLeakSecrets();
        stageRun.ShouldHaveRevokedEveryGrant();
        stageRun.ExitCode.ShouldBe(0);
        var current = await f.Run("config", "plan", declaration, false, "--appliance-configuration", staged);
        current.ShouldNotLeakSecrets();
        current.ShouldHaveRevokedEveryGrant();
        current.Output.ShouldNotContain("configuration.yaml", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_supplied_file_that_cannot_be_merged_is_named_and_stops_the_read()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var clash = await HomeAssistantConfigSetup.Appliance(f, HomeAssistantConfigSetup.Stock + "recorder:\n  purge_keep_days: 2\n");

        // Act
        var plan = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f), false, "--appliance-configuration", clash);

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldHaveRevokedEveryGrant();
        plan.ExitCode.ShouldBe(2);
        plan.Output.ShouldContain("`recorder:`", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_gateway_that_cannot_reach_the_appliance_and_a_published_name_that_does_not_answer_prove_nothing_and_stop_every_verb()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();

        // Act
        f.Appliance.Core.GatewayDown = true;

        // Assert
        foreach (var verb in new[] { "plan", "verify", "apply" })
        {
            var result = await f.Run("config", verb, HomeAssistantConfigSetup.Declaration(f));
            result.ShouldNotLeakSecrets();
            result.ShouldHaveRevokedEveryGrant();
            result.ExitCode.ShouldBe(2);
            result.Output.ShouldContain("gateway could not reach the appliance", StringComparison.Ordinal);
        }

        f.Appliance.Core.GatewayDown = false;
        var unreachable = HomeAssistantConfigSetup.Declaration(f).Replace(f.Appliance.Endpoint + "/ingress/", "http://127.0.0.1:1/", StringComparison.Ordinal);
        var planned = await f.Run("config", "plan", unreachable);
        planned.ShouldNotLeakSecrets();
        planned.ShouldHaveRevokedEveryGrant();
        planned.Output.ShouldContain("published address did not answer", StringComparison.Ordinal);
        f.Appliance.Core.ShouldHaveStagedNothingAndNotRestarted();
    }

    [Fact]
    public async Task A_refused_or_malformed_store_read_fails_every_read_only_verb()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        f.Appliance.Core.MalformedStore = true;

        // Act, Assert
        var planned = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f));
        planned.ShouldNotLeakSecrets();
        planned.ShouldHaveRevokedEveryGrant();
        planned.ExitCode.ShouldBe(2);
        f.Appliance.Core.MalformedStore = false;
        f.Appliance.Refused.Add("http/config");
        var verification = await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f));
        verification.ShouldNotLeakSecrets();
        verification.ShouldHaveRevokedEveryGrant();
        verification.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task Without_a_published_address_only_the_stored_settings_are_judged()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();

        // Act
        var plan = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f, ingress: false));

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldHaveRevokedEveryGrant();
        plan.ExitCode.ShouldBe(0, plan.Output);
        plan.Output.ReplaceLineEndings("\n").ShouldBe("pending: http-settings\n1 change(s) pending.\n");
        f.Appliance.Requests.ShouldNotContain(static request => request.Contains("/ingress/", StringComparison.Ordinal));
    }
}
