namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that staging builds the validated bytes with the delivery's own merge, reads and writes files only, and refuses every unsafe merge.</summary>
public sealed class HomeAssistantConfigStageTests
{
    [Fact]
    public async Task Staging_merges_the_declared_files_under_the_stock_line_and_splits_the_HTTP_settings_off()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var (config, http) = (f.Scratch("staged.yaml"), f.Scratch("http.json"));

        // Act
        var result = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--output", config, "--http-settings-output", http);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("configuration.yaml: pending", StringComparison.Ordinal);
        var staged = await File.ReadAllTextAsync(config, TestContext.Current.CancellationToken);
        staged.ShouldStartWith(HomeAssistantConfigSetup.Stock.TrimEnd('\n'), StringComparison.Ordinal);
        staged.ShouldContain("recorder:\n  commit_interval: 5", StringComparison.Ordinal);
        staged.ShouldNotContain("use_x_forwarded_for", StringComparison.Ordinal);
        var settings = await File.ReadAllTextAsync(http, TestContext.Current.CancellationToken);
        settings.ShouldBe("""{"use_x_forwarded_for":true,"trusted_proxies":["192.0.2.34"]}""");
        f.ShouldNotHaveBeenContacted();

        var again = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--current", config, "--output", f.Scratch("again.yaml"), "--http-settings-output", http);
        again.ShouldNotLeakSecrets();
        again.ShouldHaveRevokedEveryGrant();
        again.ExitCode.ShouldBe(0, again.Output);
        again.Output.ShouldContain("configuration.yaml: in step", StringComparison.Ordinal);
        var merged = await File.ReadAllTextAsync(f.Scratch("again.yaml"), TestContext.Current.CancellationToken);
        merged.ShouldBe(staged);
    }

    [Fact]
    public async Task The_selftest_stages_two_deliberately_invalid_inputs_instead_of_the_declared_ones()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var (config, http) = (f.Scratch("staged.yaml"), f.Scratch("http.json"));

        // Act
        var result = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--output", config, "--http-settings-output", http, "--selftest");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        var fixture = await File.ReadAllTextAsync(config, TestContext.Current.CancellationToken);
        fixture.ShouldContain("commit_interval: not-a-number", StringComparison.Ordinal);
        var settingsText = await File.ReadAllTextAsync(http, TestContext.Current.CancellationToken);
        settingsText.ShouldBe("""{"use_x_forwarded_for":true}""");
    }

    [Fact]
    public async Task A_key_that_the_appliance_already_declares_stops_staging_and_is_named()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var current = await HomeAssistantConfigSetup.Appliance(f, HomeAssistantConfigSetup.Stock + "recorder:\n  purge_keep_days: 2\n");

        // Act
        var result = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--current", current, "--output", f.Scratch("staged.yaml"), "--http-settings-output", f.Scratch("http.json"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("`recorder:`", StringComparison.Ordinal);
        File.Exists(f.Scratch("staged.yaml")).ShouldBeFalse();
    }

    [Fact]
    public async Task Without_the_HTTP_file_the_delivery_would_leave_the_proxy_answering_400_so_it_is_refused()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        Directory.CreateDirectory(f.ConfigDirectory);
        await File.WriteAllTextAsync(Path.Join(f.ConfigDirectory, "recorder.yaml"), HomeAssistantApplianceFixture.RecorderYaml, TestContext.Current.CancellationToken);

        // Act
        var result = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--output", f.Scratch("staged.yaml"), "--http-settings-output", f.Scratch("http.json"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("http.yaml is missing", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("other:\n  key: 1\n")]
    [InlineData("http:\n")]
    [InlineData("http: {}\n")]
    [InlineData("http: scalar\n")]
    [InlineData("- http\n")]
    public async Task An_HTTP_file_without_an_HTTP_mapping_is_refused(string http)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f, http);

        // Act
        var result = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--output", f.Scratch("staged.yaml"), "--http-settings-output", f.Scratch("http.json"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("no `http:` mapping", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_directory_with_only_the_HTTP_file_supplies_no_files_to_merge()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f, recorder: null);

        // Act
        var result = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--output", f.Scratch("staged.yaml"), "--http-settings-output", f.Scratch("http.json"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("No Home Assistant configuration files were supplied.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http:\n  a: &x 1\n  b: *x\n")]
    [InlineData("http:\n  a: !!str 1\n")]
    [InlineData("http:\n  ? [1, 2]\n  : x\n")]
    [InlineData("http:\n  a: 1\n  a: 2\n")]
    public async Task Tags_anchors_aliases_and_ambiguous_keys_are_not_settings(string http)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f, http);

        // Act
        var result = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--output", f.Scratch("staged.yaml"), "--http-settings-output", f.Scratch("http.json"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task Plain_scalars_take_the_types_of_the_core_schema_and_quoted_ones_stay_text()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        const string http = "http:\n  port: 8123\n  signed: -4\n  ratio: 1.5\n  exp: 2e3\n  flag: True\n  off: false\n  none: ~\n  empty:\n  quoted: \"true\"\n  word: forwarded\n  big: 99999999999999999999\n  list: [a, 1]\n  nested:\n    key: value\n";
        await HomeAssistantConfigSetup.Files(f, http);
        var output = f.Scratch("http.json");

        // Act
        var result = await f.Run("config", "stage", HomeAssistantConfigSetup.Declaration(f), false, "--output", f.Scratch("staged.yaml"), "--http-settings-output", output);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        var typed = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        typed.ShouldBe("""{"port":8123,"signed":-4,"ratio":1.5,"exp":2000,"flag":true,"off":false,"none":null,"empty":null,"quoted":"true","word":"forwarded","big":"99999999999999999999","list":["a",1],"nested":{"key":"value"}}""");
    }
}
