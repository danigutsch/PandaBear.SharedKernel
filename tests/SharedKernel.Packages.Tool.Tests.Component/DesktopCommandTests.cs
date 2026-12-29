using static SharedKernel.Packages.Tool.Tests.Component.PackagesToolHarness;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Tests how the commands report Homebrew, WinGet, and PowerShell modules; nothing is installed.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class DesktopCommandTests
{
    private const string Configuration =
        """{"version":1,"packages":{"brew":["example-tool"]},"brew":{"disableAnalytics":true},"powershellModules":[{"name":"Example","minimumVersion":"5.7.1","repository":"PSGallery"}]}""";

    [Fact]
    public async Task The_preview_lists_the_pending_steps_in_order_and_changes_nothing()
    {
        // Arrange
        using var repository = CreateRepository(Configuration);
        var tools = new FakeDesktopTools { Analytics = true, Formulae = { "another-tool 2.0" } };

        // Act
        var (exitCode, output, error) = await RunOn(repository.Path, tools.Host(repository.Path), "apply");

        // Assert
        error.ShouldBe(string.Empty);
        output.ShouldBe("""
            homebrew: turn off the Homebrew analytics (unprivileged)
            brew: install example-tool (unprivileged)
            modules: install the PowerShell module Example 5.7.1 or later from PSGallery (unprivileged)
            brew: another-tool is installed and not declared; it is not changed.
            Preview only. Pass --execute to install.

            """);
        exitCode.ShouldBe(1);
        tools.Commands.ShouldNotContain(static command => command.Contains("install --", StringComparison.Ordinal) || command.EndsWith(" off", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Execute_needs_no_elevation_and_a_second_run_has_nothing_to_do()
    {
        // Arrange
        using var repository = CreateRepository(Configuration);
        var tools = new FakeDesktopTools { Analytics = true, Formulae = { "another-tool 2.0" } };
        var host = tools.Host(repository.Path);

        // Act
        var first = await RunOn(repository.Path, host, "apply", "--execute");
        var second = await RunOn(repository.Path, host, "plan");

        // Assert
        first.ShouldBe((0, """
            homebrew: turn off the Homebrew analytics: applied
            brew: install example-tool: applied
            modules: install the PowerShell module Example 5.7.1 or later from PSGallery: applied
            brew: another-tool is installed and not declared; it is not changed.
            All 1 declared packages are installed.

            """, string.Empty));
        second.ShouldBe((0, "brew: another-tool is installed and not declared; it is not changed.\nAll 1 declared packages are installed.\n", string.Empty));
    }

    [Theory]
    [InlineData("osx-arm64", false, "winget: WinGet needs Windows, and this host is osx-arm64. The declared packages await it.\n")]
    [InlineData("win-x64", true, "winget: WinGet is refused in an elevated process; run again without elevation. The declared packages await it.\n")]
    public async Task A_refused_manager_is_reported_with_its_reason_and_the_others_are_planned(string platform, bool isElevated, string expected)
    {
        // Arrange
        using var repository = CreateRepository("""{"version":1,"packages":{"winget":["Example.App"],"cargo":["example=1.2.3"]}}""");
        var tools = new FakeDesktopTools();

        // Act
        var (exitCode, output, error) = await RunOn(repository.Path, tools.Host(repository.Path, platform, isElevated), "plan");

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldBe("cargo: install example=1.2.3\n");
        error.ShouldBe(expected);
        tools.Commands.ShouldNotContain(static command => command.StartsWith("winget", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_formula_with_two_installed_versions_fails_the_run()
    {
        // Arrange
        using var repository = CreateRepository("""{"version":1,"packages":{"brew":["wget"]}}""");
        var tools = new FakeDesktopTools { Formulae = { "wget 1.24.0 1.25.0" } };

        // Act
        var (exitCode, _, error) = await RunOn(repository.Path, tools.Host(repository.Path), "plan");

        // Assert
        exitCode.ShouldBe(2);
        error.ShouldContain("run brew cleanup", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_version_requirement_is_planned_and_not_installed()
    {
        // Arrange
        using var repository = CreateRepository("""{"version":1,"packages":{"brew":["ripgrep","wget=1.25.0"]}}""");
        var tools = new FakeDesktopTools { Formulae = { "wget 1.24.0" } };

        // Act
        var (exitCode, output, error) = await RunOn(repository.Path, tools.Host(repository.Path, "linux-x64"), "apply");

        // Assert
        exitCode.ShouldBe(1);
        error.ShouldBe(string.Empty);
        output.ShouldBe("brew: install ripgrep (unprivileged)\nbrew: change wget from 1.24.0 to 1.25.0 (unsupported)\nPreview only. Pass --execute to install.\n");
    }

    [Fact]
    public async Task A_declared_service_owner_installs_through_sudo_without_an_elevation_option()
    {
        // Arrange
        using var repository = CreateRepository("""{"version":1,"packages":{"brew":["ripgrep"]},"brew":{"serviceOwner":"example-service"}}""");
        var tools = new FakeDesktopTools { IsHomebrewOfService = true };

        // Act
        var result = await RunOn(repository.Path, tools.Host(repository.Path), "apply", "--execute");

        // Assert
        result.ShouldBe((0, "brew: install ripgrep: applied\nAll 1 declared packages are installed.\n", string.Empty));
        tools.Commands.ShouldContain("sudo -k -n -H -u example-service -- /opt/homebrew/bin/brew bundle install --no-upgrade --file=-");
    }

    [Fact]
    public async Task The_homebrew_of_an_excluded_account_is_left_out_with_a_line_that_says_so()
    {
        // Arrange
        using var repository = CreateRepository("""{"version":1,"packages":{"brew":["ripgrep"]},"brew":{"excludedOwner":"example-service"}}""");
        var tools = new FakeDesktopTools { IsHomebrewOfService = true };

        // Act
        var (exitCode, output, error) = await RunOn(repository.Path, tools.Host(repository.Path), "plan");

        // Assert
        exitCode.ShouldBe(0);
        error.ShouldBe(string.Empty);
        output.ShouldBe("brew: the excluded account example-service owns Homebrew; its packages are left out.\nAll 0 declared packages are installed.\n");
    }

    [Fact]
    public async Task Available_upgrades_are_lines_that_do_not_change_the_exit_code()
    {
        // Arrange
        using var repository = CreateRepository("""{"version":1,"packages":{"brew":["wget"]},"brew":{"reportOutdated":true}}""");
        var tools = new FakeDesktopTools { Formulae = { "wget 1.24.0" }, Upgrades = { "wget", "example\u001b" } };
        var host = tools.Host(repository.Path);
        const string expected = """
            brew: example\u001B has a newer version; it is not upgraded.
            brew: wget has a newer version; it is not upgraded.
            All 1 declared packages are installed.

            """;

        // Act
        var plan = await RunOn(repository.Path, host, "plan");
        var apply = await RunOn(repository.Path, host, "apply", "--execute");

        // Assert
        plan.ShouldBe((0, expected, string.Empty));
        apply.ShouldBe((0, expected, string.Empty));
    }

    [Fact]
    public async Task Upgrades_that_a_plan_does_not_read_are_a_notice()
    {
        // Arrange
        using var repository = CreateRepository("""{"version":1,"packages":{},"brew":{"serviceOwner":"example-service","reportOutdated":true}}""");
        var tools = new FakeDesktopTools { IsHomebrewOfService = true };

        // Act
        var result = await RunOn(repository.Path, tools.Host(repository.Path), "plan");

        // Assert
        result.ShouldBe((0, """
            brew: the available upgrades are listed only after an apply, because brew outdated can update Homebrew when it runs as example-service.
            All 0 declared packages are installed.

            """, string.Empty));
    }
}
