namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the appliance's own check and the read-only verbs report what is wrong without changing anything and without echoing the appliance's text.</summary>
public sealed class HomeAssistantConfigCheckTests
{
    [Fact]
    public async Task A_valid_configuration_passes_the_check_and_an_invalid_one_fails_it_without_echoing_why()
    {
        using var f = new HomeAssistantApplianceFixture();
        var valid = await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f));
        valid.ExitCode.ShouldBe(0, valid.Output);
        valid.Output.ShouldContain("Configuration valid.", StringComparison.Ordinal);

        f.Appliance.Core.ConfigurationValid = false;
        var invalid = await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f));
        invalid.ExitCode.ShouldBe(1);
        invalid.Output.ShouldContain("invalid: configuration", StringComparison.Ordinal);
        invalid.Output.ShouldNotContain("upstream", StringComparison.Ordinal);
        f.Appliance.Core.RestartCalls.ShouldBe(0);
    }

    [Fact]
    public async Task A_check_with_a_wrong_or_missing_credential_changes_nothing_and_reads_nothing()
    {
        using var f = new HomeAssistantApplianceFixture();
        f.Secrets["OWNER_CREDENTIAL"] = "synthetic-wrong";
        (await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f))).ExitCode.ShouldBe(1);
        f.Secrets.Remove("OWNER_CREDENTIAL");
        f.Appliance.Requests.Clear();
        (await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f))).ExitCode.ShouldBe(1);
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unrecognised_check_answer_is_a_failure_and_not_a_pass()
    {
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Replacements["POST /api/config/core/check_config"] = (200, """{"result":"maybe"}""");
        (await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f))).ExitCode.ShouldBe(1);
        f.Appliance.Replacements["POST /api/config/core/check_config"] = (200, "{}");
        (await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f))).ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task Plan_names_each_pending_item_and_changes_nothing_and_verify_fails_on_the_same_drift()
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        var plan = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f));
        plan.ExitCode.ShouldBe(0, plan.Output);
        plan.Output.ReplaceLineEndings("\n").ShouldBe("pending: http-settings\npending: ingress\ningress: untrusted (400)\n2 change(s) pending.\n");
        (await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f))).ExitCode.ShouldBe(1);
        f.Appliance.Core.Staged.ShouldBeEmpty();
        f.Appliance.Core.RestartCalls.ShouldBe(0);
        f.Appliance.Commands.ShouldNotContain("http/config/configure");
        f.Appliance.Commands.ShouldNotContain("http/config/promote");
    }

    [Fact]
    public async Task Verify_fails_on_an_invalid_configuration_even_when_everything_else_is_in_step()
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        (await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f))).ExitCode.ShouldBe(0);
        (await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f))).ExitCode.ShouldBe(0);
        f.Appliance.Core.ConfigurationValid = false;
        var verify = await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f));
        verify.ExitCode.ShouldBe(1);
        verify.Output.ShouldContain("invalid: configuration", StringComparison.Ordinal);
        verify.Output.ShouldContain("pending", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_supplied_configuration_file_that_lacks_the_region_is_reported_and_one_that_has_it_is_in_step()
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        var declaration = HomeAssistantConfigSetup.Declaration(f);
        var stale = await HomeAssistantConfigSetup.Appliance(f, HomeAssistantConfigSetup.Stock);
        var plan = await f.Run("config", "plan", declaration, false, "--appliance-configuration", stale);
        plan.Output.ShouldContain("pending: configuration.yaml", StringComparison.Ordinal);

        var staged = f.Scratch("staged.yaml");
        (await f.Run("config", "stage", declaration, false, "--output", staged, "--http-settings-output", f.Scratch("http.json"))).ExitCode.ShouldBe(0);
        var current = await f.Run("config", "plan", declaration, false, "--appliance-configuration", staged);
        current.Output.ShouldNotContain("configuration.yaml", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_supplied_file_that_cannot_be_merged_is_named_and_stops_the_read()
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        var clash = await HomeAssistantConfigSetup.Appliance(f, HomeAssistantConfigSetup.Stock + "recorder:\n  purge_keep_days: 2\n");
        var plan = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f), false, "--appliance-configuration", clash);
        plan.ExitCode.ShouldBe(1);
        plan.Output.ShouldContain("`recorder:`", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_gateway_that_cannot_reach_the_appliance_and_a_published_name_that_does_not_answer_prove_nothing_and_stop_every_verb()
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        f.Appliance.Core.GatewayDown = true;
        foreach (var verb in new[] { "plan", "verify", "apply" })
        {
            var result = await f.Run("config", verb, HomeAssistantConfigSetup.Declaration(f));
            result.ExitCode.ShouldBe(1);
            result.Output.ShouldContain("gateway could not reach the appliance", StringComparison.Ordinal);
        }

        f.Appliance.Core.GatewayDown = false;
        var unreachable = HomeAssistantConfigSetup.Declaration(f).Replace(f.Appliance.Endpoint + "/ingress/", "http://127.0.0.1:1/", StringComparison.Ordinal);
        (await f.Run("config", "plan", unreachable)).Output.ShouldContain("published address did not answer", StringComparison.Ordinal);
        f.Appliance.Core.Staged.ShouldBeEmpty();
        f.Appliance.Core.RestartCalls.ShouldBe(0);
    }

    [Fact]
    public async Task A_refused_or_malformed_store_read_fails_every_read_only_verb()
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        f.Appliance.Core.MalformedStore = true;
        (await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f))).ExitCode.ShouldBe(1);
        f.Appliance.Core.MalformedStore = false;
        f.Appliance.Refused.Add("http/config");
        (await f.Run("config", "verify", HomeAssistantConfigSetup.Declaration(f))).ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task Without_a_published_address_only_the_stored_settings_are_judged()
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        var plan = await f.Run("config", "plan", HomeAssistantConfigSetup.Declaration(f, ingress: false));
        plan.ExitCode.ShouldBe(0, plan.Output);
        plan.Output.ReplaceLineEndings("\n").ShouldBe("pending: http-settings\n1 change(s) pending.\n");
        f.Appliance.Requests.ShouldNotContain(static request => request.Contains("/ingress/", StringComparison.Ordinal));
    }
}
