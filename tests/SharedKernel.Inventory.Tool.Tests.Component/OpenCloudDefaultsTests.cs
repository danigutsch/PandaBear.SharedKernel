namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the production defaults read the process environment, find commands on the path and fail closed when nothing answers.</summary>
public sealed class OpenCloudDefaultsTests
{
    [Fact]
    public async Task Verify_reads_the_process_environment_and_treats_an_unreachable_server_as_a_failure()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        using var variable = new ScopedEnvironmentVariable("OPENCLOUD_DEFAULTS_TEST_TOKEN", "fixture-token");
        var site = await fixture.Write("token.yml", OpenCloudFixture.Declaration.Replace("https://cloud.example.test/", "http://127.0.0.1:9/", StringComparison.Ordinal));

        // Act
        var (exit, _, error) = await InventoryCommandHarness.Invoke("opencloud", "token", "verify", "--site", site, "--user", "alice", "--token-env", "OPENCLOUD_DEFAULTS_TEST_TOKEN", "--timeout", "2");

        // Assert
        exit.ShouldBe(1);
        error.ShouldContain("does not authenticate", StringComparison.Ordinal);
        error.ShouldNotContain("fixture-token", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_without_the_environment_variable_stops_before_connecting()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        var site = await fixture.Write("token.yml", OpenCloudFixture.Declaration);

        // Act
        var (exit, _, error) = await InventoryCommandHarness.Invoke("opencloud", "token", "verify", "--site", site, "--user", "alice", "--token-env", "OPENCLOUD_DEFAULTS_TEST_ABSENT");

        // Assert
        exit.ShouldBe(2);
        error.ShouldContain("MISSING", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mint_searches_the_path_for_the_declared_command_and_stops_when_it_is_absent()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        // WHY: A variable of its own: the process environment is shared with every test that runs in parallel.
        using var variable = new ScopedEnvironmentVariable("OPENCLOUD_DEFAULTS_ADMIN_TOKEN", "fixture-admin");
        var site = await fixture.Write("token.yml", OpenCloudFixture.Declaration.Replace("switchctl", "no-such-switch-command-here", StringComparison.Ordinal)
            .Replace("OC_ADMIN_TOKEN", "OPENCLOUD_DEFAULTS_ADMIN_TOKEN", StringComparison.Ordinal));

        // Act
        var (exit, _, error) = await InventoryCommandHarness.Invoke("opencloud", "token", "mint", "--site", site, "--user", "alice", "--output", fixture.InDirectory("a.token"));

        // Assert
        exit.ShouldBe(2);
        error.ShouldContain("cannot be found", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_verify_treats_an_unreachable_instance_as_a_failure()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();

        // Act
        var (exit, _, error) = await InventoryCommandHarness.Invoke("opencloud", "restore", "verify", "--site",
            await fixture.Write("restore.yml", fixture.Declaration(server: "http://127.0.0.1:9/")), "--timeout", "2");

        // Assert
        exit.ShouldBe(2);
        error.ShouldContain("nothing was proven", StringComparison.Ordinal);
    }
}
