namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Tests how <c>plan</c> and <c>apply</c> report the Nix phase; nothing is installed.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class NixCommandTests
{
    private const string Digest = "0000000000000000000000000000000000000000000000000000000000000000";
    private const string Nix =
        $$""" "nix":{"release":"1.2.3","archiveSha256":"{{Digest}}","installerSha256":"{{Digest}}","experimentalFeatures":["nix-command","flakes"]}""";

    private const string Configuration = $$"""{"version":1,"packages":{},{{Nix}}}""";

    [Fact]
    public async Task Plan_reports_the_pending_installation()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var tools = new FakeNixTools(installed: false);

        // Act
        var (exitCode, output, error) = await PackagesToolHarness.RunOn(repository.Path, tools.Host(repository.Path), "plan");

        // Assert
        error.ShouldBe(string.Empty);
        output.ShouldBe("""
            nix: install Nix 1.2.3 in multi-user daemon mode and enable nix-command, flakes
            Setup steps pending: 1.
            0 of 0 declared packages need a change.

            """);
        exitCode.ShouldBe(1);
    }

    [Fact]
    public async Task Apply_previews_the_installation_before_the_packages_of_the_account()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository($$"""{"version":1,"packages":{"npm":["example=1.2.3"]},{{Nix}}}""");
        var tools = new FakeNixTools(installed: false);

        // Act
        var (exitCode, output, _) = await PackagesToolHarness.RunOn(repository.Path, tools.Host(repository.Path), "apply");

        // Assert
        output.ShouldBe("""
            nix: install Nix 1.2.3 in multi-user daemon mode and enable nix-command, flakes (elevated)
            npm: install example=1.2.3 (unprivileged)
            Preview only. Pass --execute to install.

            """);
        exitCode.ShouldBe(1);
        tools.Commands.ShouldNotContain(static command => command.StartsWith("sudo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Execute_without_elevation_refuses_the_steps()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var tools = new FakeNixTools(installed: true);

        // Act
        var (exitCode, output, _) = await PackagesToolHarness.RunOn(repository.Path, tools.Host(repository.Path), "apply", "--execute");

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldStartWith("nix: enable and start nix-daemon.socket: elevation denied; pass --allow-elevation\n", StringComparison.Ordinal);
        tools.Commands.ShouldNotContain(static command => command.StartsWith("sudo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Execute_with_elevation_applies_the_steps_and_the_next_run_has_nothing_to_do()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var tools = new FakeNixTools(installed: true);
        string[] command = ["apply", "--execute", "--allow-elevation"];

        // Act
        var first = await PackagesToolHarness.RunOn(repository.Path, tools.Host(repository.Path), command);
        var commands = tools.Commands.ToList();
        var second = await PackagesToolHarness.RunOn(repository.Path, tools.Host(repository.Path), command);

        // Assert
        first.ShouldBe((0, """
            nix: enable and start nix-daemon.socket: applied
            nix: enable nix-command, flakes in /etc/nix/nix.conf: applied
            All 0 declared packages are installed.

            """, string.Empty));
        second.ShouldBe((0, "All 0 declared packages are installed.\n", string.Empty));
        commands.IndexOf("/usr/bin/sudo -k").ShouldBeGreaterThan(commands.FindLastIndex(static line => line.StartsWith("sudo /", StringComparison.Ordinal)));
        tools.Commands.Skip(commands.Count).ShouldNotContain(static line => line.Contains("sudo ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nix_is_set_up_and_sudo_forgets_its_credentials_once_before_any_installer_of_the_account()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository($$"""{"version":1,"packages":{"npm":["example=1.2.3"]},"prerequisites":{"apt":["snapd"]},{{Nix}}}""");
        var tools = new FakeNixTools(installed: true);

        // Act
        await PackagesToolHarness.RunOn(repository.Path, tools.Host(repository.Path), "apply", "--execute", "--allow-elevation");

        // Assert
        var commands = tools.Commands.ToList();
        var forget = commands.IndexOf("/usr/bin/sudo -k");
        commands.Count(static command => command == "/usr/bin/sudo -k").ShouldBe(1);
        commands.IndexOf("sudo /usr/bin/systemctl enable --now nix-daemon.socket").ShouldBeInRange(0, forget);
        commands.FindLastIndex(static command => command.StartsWith("sudo /", StringComparison.Ordinal)).ShouldBeLessThan(forget);
        commands.FindIndex(static command => command.StartsWith("/fake/", StringComparison.Ordinal)).ShouldBeGreaterThan(forget);
        commands.ShouldContain(static command => command.StartsWith("/fake/npm install", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_canceled_run_prints_that_sudo_kept_its_credentials()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        using var cancellation = new CancellationTokenSource();
        var tools = new FakeNixTools(installed: true) { DuringEnable = cancellation.Cancel, KeepsCredentials = true };

        // Act
        var (exitCode, _, error) = await PackagesToolHarness.RunUntil(
            cancellation, repository.Path, tools.Host(repository.Path), "apply", "--execute", "--allow-elevation");

        // Assert
        error.ShouldContain("sudo failed with exit code 1", StringComparison.Ordinal);
        error.ShouldContain("Run sudo -k", StringComparison.Ordinal);
        exitCode.ShouldBe(2);
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Another_platform_is_an_error(string command)
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var tools = new FakeNixTools(installed: false);

        // Act
        var (exitCode, _, error) = await PackagesToolHarness.RunOn(repository.Path, tools.Host(repository.Path, "linux-arm64"), command);

        // Assert
        exitCode.ShouldBe(2);
        error.ShouldBe("nix: the pinned Nix release is only for linux-x64, and this host is linux-arm64. Remove the nix section from the declaration of this host.\n");
    }

    [Fact]
    public async Task An_invalid_section_fails_before_anything_runs()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration.Replace("1.2.3", "latest", StringComparison.Ordinal));
        var tools = new FakeNixTools(installed: false);

        // Act
        var (exitCode, _, error) = await PackagesToolHarness.RunOn(repository.Path, tools.Host(repository.Path), "plan");

        // Assert
        exitCode.ShouldBe(2);
        error.ShouldStartWith(".config/sharedkernel-packages.json: $.nix.release must be a release of three numbers", StringComparison.Ordinal);
        tools.Commands.ShouldBeEmpty();
    }
}
