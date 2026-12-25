using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that Homebrew is used from its declared prefix, without elevation, and only in the declared state.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class HomebrewSetupTests
{
    private const string Brew = "/opt/homebrew/bin/brew";
    private const string Declaration = """{"brew":["example-app","example-tool"]}""";
    private const string Casks = """ "brew":{"casks":["example-app"]}""";
    private const string Mixed = """{"brew":["example-tool"],"cargo":["example=1.2.3"]}""";

    [Fact]
    public async Task Formulae_and_casks_are_installed_by_their_kind_and_a_second_run_does_nothing()
    {
        // Arrange
        using var scenario = new DesktopScenario(Declaration, Casks);
        var plan = await scenario.Plan();
        var previewed = scenario.Host.Writes.Count;

        // Act
        var report = await scenario.Apply();

        // Assert
        previewed.ShouldBe(0);
        plan.IsComplete.ShouldBeTrue();
        plan.Packages.Managers.ShouldHaveSingleItem().Changes.Select(static change => (change.Requirement.Name.Value, SystemPackageInstaller.Classify(PackageManagerKind.Brew, change)))
            .ShouldBe([("example-app", PackageChangePrivilege.Unprivileged), ("example-tool", PackageChangePrivilege.Unprivileged)]);
        report.ShouldBeComplete();
        string[] installed = [Brew + " install --cask example-app", Brew + " install --formula example-tool"];
        scenario.Host.Writes.ShouldBe(installed);
        var second = await scenario.Apply();
        second.ShouldBeComplete();
        scenario.Host.Writes.ShouldBe(installed);
    }

    [Theory]
    [InlineData("osx-arm64", "native", "/opt/homebrew", "/opt/homebrew", "-f %u")]
    [InlineData("osx-x64", "native", "/usr/local", "/usr/local/Homebrew", "-f %u")]
    [InlineData("linux-x64", "native", "/home/linuxbrew/.linuxbrew", "/home/linuxbrew/.linuxbrew", "--format=%u")]
    [InlineData("linux-arm64", "/srv/brew", "/srv/brew", "/srv/brew", "--format=%u")]
    public async Task The_program_comes_from_the_declared_prefix(string platform, string declared, string prefix, string owned, string format)
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""", $$""" "brew":{"prefix":"{{declared}}"}""") { Platform = platform };
        scenario.Host.Owners.Clear();
        scenario.InstallHomebrew(prefix, owned);

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Commands.ShouldContain($"/usr/bin/stat {format} -- {owned} {prefix}/bin/brew");
        scenario.Host.Writes.ShouldBe([prefix + "/bin/brew install --formula example-tool"]);
        scenario.Host.Runs.Select(static run => run.FileName).Distinct().ShouldBe(["/usr/bin/id", "/usr/bin/stat", prefix + "/bin/brew"]);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_planted_program_on_the_path_or_in_a_search_path_is_never_run()
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""", """ "installation":{"searchPaths":[".local/bin"]}""");
        FakeExecutable.WriteScript(Path.Combine(scenario.Home, ".local", "bin", "brew"), "exit 0\n");
        await scenario.Apply();
        scenario.Host.Owners.Clear();
        var runs = scenario.Host.Runs.Count;

        // Act
        var report = await scenario.Apply();

        // Assert
        scenario.Host.Runs.Take(runs).Select(static run => run.FileName).Distinct().ShouldBe(["/usr/bin/id", "/usr/bin/stat", Brew]);
        scenario.Host.Runs.Skip(runs).Select(static run => run.FileName).Distinct().ShouldBe(["/usr/bin/id", "/usr/bin/stat"]);
        report.Remaining.Packages.MissingTools.ShouldHaveSingleItem().Detail.ShouldBe(Brew + " was not found.");
    }

    [Theory]
    [InlineData("501", "502", "501", "does not belong to the current account")]
    [InlineData("501", "501", "502", "does not belong to the current account")]
    [InlineData("501", "0", "0", "does not belong to the current account")]
    [InlineData("0", "0", "0", "never runs as root")]
    [InlineData("", "", "", "could not be determined")]
    public async Task Homebrew_of_another_account_is_a_problem_and_never_run(string account, string prefixOwner, string programOwner, string reason)
    {
        // Arrange
        using var scenario = new DesktopScenario(Mixed);
        scenario.Host.Account = account;
        scenario.Host.Owners[DesktopScenario.Prefix] = prefixOwner;
        scenario.Host.Owners[Brew] = programOwner;

        // Act
        var report = await scenario.Apply(allowElevation: true);

        // Assert
        report.IsComplete.ShouldBeFalse();
        var problem = report.Remaining.Packages.MissingTools.ShouldHaveSingleItem();
        problem.Manager.ShouldBe(PackageManagerKind.Brew);
        problem.Detail.ShouldNotBeNull().ShouldContain(reason, StringComparison.Ordinal);
        scenario.Host.Commands.ShouldNotContain(static command => command.Contains("brew ", StringComparison.Ordinal) && !command.StartsWith("/usr/bin/stat", StringComparison.Ordinal));
        scenario.Host.Commands.ShouldNotContain(static command => command.Contains("sudo", StringComparison.Ordinal));
        report.Packages.ShouldHaveSingleItem().Manager.ShouldBe(PackageManagerKind.Cargo, "The other manager still runs.");
    }

    [Theory]
    [InlineData("502")]
    [InlineData(null)]
    public async Task Homebrew_never_runs_with_the_home_directory_of_another_account(string? owner)
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""");
        scenario.Host.Owners.Remove(scenario.Home);
        if (owner is not null)
        {
            scenario.Host.Owners[scenario.Home] = owner;
        }

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.Packages.MissingTools.ShouldHaveSingleItem().Detail
            .ShouldBe($"The home directory {scenario.Home} does not belong to the current account, so Homebrew is not used.");
        scenario.Host.Commands.ShouldNotContain(static command => command.StartsWith(Brew, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_elevated_run_never_starts_homebrew()
    {
        // Arrange
        using var scenario = new DesktopScenario(Declaration) { IsElevated = true };

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.Packages.MissingTools.ShouldHaveSingleItem().Detail.ShouldNotBeNull().ShouldContain("never runs as root", StringComparison.Ordinal);
        scenario.Host.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("win-x64")]
    [InlineData("other-x64")]
    public async Task A_platform_without_a_native_prefix_is_a_problem(string platform)
    {
        // Arrange
        using var scenario = new DesktopScenario(Declaration) { Platform = platform };

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Packages.MissingTools.ShouldHaveSingleItem().Detail.ShouldBe($"Homebrew has no native prefix on {platform}.");
        scenario.Host.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("example-tool", false)]
    [InlineData("unwanted", true)]
    public async Task A_forbidden_package_stops_homebrew_before_any_write(string forbidden, bool installed)
    {
        // Arrange
        using var scenario = new DesktopScenario(Mixed, $$""" "brew":{"forbidden":["{{forbidden}}"],"disableAnalytics":true}""");
        scenario.Host.Analytics = "InfluxDB analytics are enabled.\n";
        if (installed)
        {
            scenario.Host.Dependencies.Add(forbidden);
        }

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        var problem = report.Remaining.Problems.ShouldHaveSingleItem();
        problem.Phase.ShouldBe(PackageSetupPhase.Homebrew);
        problem.Message.ShouldContain($"{forbidden} is forbidden", StringComparison.Ordinal);
        scenario.Host.Writes.ShouldHaveSingleItem().ShouldContain("cargo-binstall", StringComparison.Ordinal);
        report.Packages.Select(static change => (change.Manager, change.Outcome)).ShouldBe([
            (PackageManagerKind.Cargo, PackageChangeOutcome.Applied), (PackageManagerKind.Brew, PackageChangeOutcome.Failed)]);
        report.Packages[1].Detail.ShouldBe("not attempted, because Homebrew is not as declared.");
    }

    [Fact]
    public async Task A_forbidden_cask_is_found_too()
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", """ "brew":{"forbidden":["unwanted"]}""");
        scenario.Host.Casks.Add("unwanted");

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Problems.ShouldHaveSingleItem().Message.ShouldContain("unwanted is forbidden", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_installed_kind_that_contradicts_the_declaration_is_a_problem()
    {
        // Arrange
        using var scenario = new DesktopScenario(Declaration, Casks);
        scenario.Host.Formulae.Add("example-app");
        scenario.Host.Casks.Add("example-tool");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.Problems.Select(static problem => problem.Message).ShouldBe([
            "example-app is declared as a cask and installed as a formula; it is not changed.",
            "example-tool is declared as a formula and installed as a cask; it is not changed.",
        ]);
        scenario.Host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Analytics_are_turned_off_before_anything_is_installed()
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""", """ "brew":{"disableAnalytics":true}""");
        scenario.Host.Analytics = "InfluxDB analytics are enabled.\nGoogle Analytics were destroyed.\n";
        var plan = await scenario.Plan();

        // Act
        var report = await scenario.Apply();

        // Assert
        plan.ShouldHavePending("turn off the Homebrew analytics");
        plan.Steps[0].Privilege.ShouldBe(PackageChangePrivilege.Unprivileged);
        report.ShouldBeComplete();
        scenario.Host.Writes.ShouldBe([Brew + " analytics off", Brew + " install --formula example-tool"]);
        var second = await scenario.Apply();
        second.Steps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("InfluxDB analytics are disabled.\n", 0)]
    [InlineData("InfluxDB analytics are enabled.\nGoogle Analytics are disabled.\n", 1)]
    public async Task Analytics_are_pending_only_while_one_is_on(string state, int pending)
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", """ "brew":{"disableAnalytics":true}""");
        scenario.Host.Analytics = state;

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Steps.Count.ShouldBe(pending);
        plan.Problems.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unreadable_analytics_state_is_a_problem()
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", """ "brew":{"disableAnalytics":true}""");
        scenario.Host.Analytics = "something else\n";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.Problems.ShouldHaveSingleItem().Message.ShouldBe("brew printed an analytics state that cannot be read.");
        scenario.Host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Analytics_that_stay_on_fail_and_nothing_is_installed()
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""", """ "brew":{"disableAnalytics":true}""");
        scenario.Host.Analytics = "InfluxDB analytics are enabled.\n";
        scenario.Host.KeepsAnalytics = true;

        // Act
        var report = await scenario.Apply();

        // Assert
        var step = report.Steps.ShouldHaveSingleItem();
        step.Outcome.ShouldBe(PackageChangeOutcome.Failed);
        step.Detail.ShouldBe("The Homebrew analytics are still on.");
        scenario.Host.Writes.ShouldBe([Brew + " analytics off"]);
        report.Remaining.Steps.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Without_the_setting_the_analytics_are_not_read()
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""");

        // Act
        await scenario.Apply();

        // Assert
        scenario.Host.Commands.ShouldNotContain(static command => command.Contains("analytics", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Undeclared_packages_are_information_and_never_removed()
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""");
        scenario.Host.Formulae.UnionWith(["example-tool", "another-tool"]);
        scenario.Host.Dependencies.Add("a-library");
        scenario.Host.Casks.Add("another-app");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        report.Remaining.UndeclaredHomebrewPackages.ShouldBe(["another-app", "another-tool"]);
        scenario.Host.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("list --formula -1", PackageSetupPhase.Homebrew)]
    [InlineData("list --cask -1", PackageSetupPhase.Homebrew)]
    [InlineData("--installed-on-request", PackageSetupPhase.Homebrew)]
    public async Task An_unreadable_list_is_a_problem_and_nothing_is_installed(string failing, PackageSetupPhase phase)
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""");
        scenario.Host.Failing = failing;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.Problems.ShouldHaveSingleItem().Phase.ShouldBe(phase);
        scenario.Host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_installation_does_not_stop_the_next_one_and_stays_pending()
    {
        // Arrange
        using var scenario = new DesktopScenario(Declaration, Casks);
        scenario.Host.Failing = "install --cask";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Packages.Select(static change => change.Outcome).ShouldBe([PackageChangeOutcome.Failed, PackageChangeOutcome.Applied]);
        report.Remaining.Packages.ChangeCount.ShouldBe(1);
        report.IsComplete.ShouldBeFalse();
    }

    [Theory]
    [InlineData("1.0", 0)]
    [InlineData("2.0", 1)]
    public async Task A_version_is_compared_and_never_installed(string version, int differing)
    {
        // Arrange
        using var scenario = new DesktopScenario($$"""{"brew":["example-tool={{version}}"]}""");
        scenario.Host.Formulae.Add("example-tool");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.Packages.ChangeCount.ShouldBe(differing);
        report.Packages.ShouldAllSatisfy(static change => change.Outcome.ShouldBe(PackageChangeOutcome.Unsupported));
        scenario.Host.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("false", true)]
    [InlineData("true", false)]
    public async Task Every_run_has_the_fixed_environment(string allowSudo, bool noSudo)
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""", $$""" "brew":{"allowSudo":{{allowSudo}},"disableAnalytics":true}""");
        scenario.Host.Analytics = "InfluxDB analytics are enabled.\n";

        // Act
        await scenario.Apply();

        // Assert
        var install = scenario.Host.Runs.ShouldHaveSingleItem(static run => run.ArgumentList.Contains("install"));
        install.WorkingDirectory.ShouldBe(scenario.Home);
        install.Environment.ContainsKey("HOMEBREW_NO_SUDO").ShouldBe(noSudo);
        scenario.Host.Runs.Where(static run => run.FileName == Brew).ShouldAllSatisfy(static run =>
        {
            run.Environment["LC_ALL"].ShouldBe("C");
            run.Environment["HOMEBREW_NO_AUTO_UPDATE"].ShouldBe("1");
            run.Environment["HOMEBREW_NO_INSTALL_UPGRADE"].ShouldBe("1");
            run.Environment["HOMEBREW_NO_INSTALL_CLEANUP"].ShouldBe("1");
            run.Environment["HOMEBREW_NO_INSTALLED_DEPENDENTS_CHECK"].ShouldBe("1");
        });
    }

    [Fact]
    public async Task A_missing_homebrew_without_declared_packages_is_a_problem_of_its_phase()
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", """ "brew":{"disableAnalytics":true}""");
        scenario.Host.Owners.Clear();

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Problems.ShouldHaveSingleItem().Message.ShouldBe(Brew + " was not found.");
        plan.Packages.MissingTools.ShouldBeEmpty();
    }
}
