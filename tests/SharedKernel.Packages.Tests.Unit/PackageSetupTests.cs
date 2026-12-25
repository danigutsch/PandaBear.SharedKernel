namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the order and the independence of the phases of a setup.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class PackageSetupTests
{
    [Fact]
    public async Task A_plan_of_one_manager_holds_only_its_phases_and_packages()
    {
        // Arrange
        using var scenario = new DesktopScenario(
            """{"brew":["example-tool"],"cargo":["example=1.2.3"]}""",
            """ "brew":{"disableAnalytics":true},"powershellModules":[{"name":"Example","minimumVersion":"1.0.0","repository":"PSGallery"}]""");
        scenario.Host.Analytics = "InfluxDB analytics are enabled.\n";
        var setup = await scenario.Setup();

        // Act
        var brew = await setup.Plan(PackageManagerKind.Brew, TestContext.Current.CancellationToken);
        var cargo = await setup.Plan(PackageManagerKind.Cargo, TestContext.Current.CancellationToken);

        // Assert
        brew.Steps.ShouldHaveSingleItem().Phase.ShouldBe(PackageSetupPhase.Homebrew);
        brew.Packages.Managers.ShouldHaveSingleItem().Manager.ShouldBe(PackageManagerKind.Brew);
        cargo.Steps.ShouldBeEmpty();
        cargo.Packages.Managers.ShouldHaveSingleItem().Manager.ShouldBe(PackageManagerKind.Cargo);
        scenario.Host.Commands.ShouldNotContain(static command => command.Contains("pwsh", StringComparison.Ordinal));
    }

    private const string Prerequisites = """ "prerequisites":{"apt":["flatpak","snapd"]}""";

    [LinuxFact]
    public async Task A_fresh_host_reaches_the_whole_declaration_in_one_run()
    {
        // Arrange
        using var scenario = new PackageSetupScenario("""{"apt":["example-tool"]}""", $$"""
            {{Prerequisites}},
            "sources":{"apt":{{PackageSetupScenario.VendorSource["{\"apt\":".Length..^1]}},"flatpak":[{"name":"apps","url":"https://apps.example.com/repo/apps.flatpakrepo"}]},
            "mise":{"tools":[{"name":"node","version":"24"}]},
            "snapConnections":[{"snap":"tool","plug":"network"}]
            """);

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        report.Steps.Select(static step => step.Step.Description).ShouldBe([
            "configure the apt repository vendor",
            "refresh the apt package index",
            "install the apt package flatpak",
            "install the apt package snapd",
            "add the Flatpak remote apps from https://apps.example.com/repo/apps.flatpakrepo",
            "connect tool:network",
            "select node@24 with mise",
        ]);
        var commands = scenario.Host.Commands.ToList();
        var package = commands.FindIndex(static command => command.EndsWith("install -- example-tool", StringComparison.Ordinal));
        var connection = commands.FindIndex(static command => command.Contains("snap connect ", StringComparison.Ordinal));
        package.ShouldBeGreaterThan(commands.FindIndex(static command => command.Contains("remote-add", StringComparison.Ordinal)));
        package.ShouldBeLessThan(connection);
        connection.ShouldBeLessThan(commands.FindIndex(static command => command.Contains("mise use", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Prerequisites_are_installed_one_by_one_without_removals()
    {
        // Arrange
        using var scenario = new PackageSetupScenario("{}", Prerequisites);
        scenario.Host.SetPackage("flatpak");
        var plan = await scenario.Plan();

        // Act
        var report = await scenario.Apply();

        // Assert
        plan.ShouldHavePending("install the apt package snapd");
        report.ShouldBeComplete();
        scenario.Host.Elevated.ShouldBe(["sudo /usr/bin/apt-get --no-remove -y install -- snapd"]);
        var second = await scenario.Apply();
        second.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_prerequisite_does_not_stop_the_next_one()
    {
        // Arrange
        using var scenario = new PackageSetupScenario("{}", Prerequisites);
        scenario.Host.Unavailable.Add("flatpak");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps.Select(static step => step.Outcome).ShouldBe([PackageChangeOutcome.Failed, PackageChangeOutcome.Applied]);
        report.Remaining.ShouldHavePending("install the apt package flatpak");
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task Refused_elevation_installs_no_prerequisite()
    {
        // Arrange
        using var scenario = new PackageSetupScenario("{}", Prerequisites);

        // Act
        var report = await scenario.Apply(allowElevation: false);

        // Assert
        report.Steps.Select(static step => step.Outcome).ShouldBe([PackageChangeOutcome.ElevationDenied, PackageChangeOutcome.ElevationDenied]);
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unreadable_installed_packages_are_a_problem_of_the_prerequisites()
    {
        // Arrange
        using var scenario = new PackageSetupScenario("{}", Prerequisites);
        scenario.Host.Failing = "dpkg-query";

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Steps.ShouldBeEmpty();
        plan.Problems.ShouldHaveSingleItem().Phase.ShouldBe(PackageSetupPhase.Prerequisites);
        plan.IsComplete.ShouldBeFalse();
    }

    [LinuxFact]
    public async Task Failed_apt_sources_stop_apt_packages_but_not_other_managers()
    {
        // Arrange
        using var scenario = new PackageSetupScenario(
            """{"apt":["example-tool"],"cargo":["example=1.2.3"]}""", $"{Prerequisites},\"sources\":{PackageSetupScenario.VendorSource}");
        scenario.Host.Failing = "apt-get --error-on=any update";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps.Where(static step => step.Step.Phase == PackageSetupPhase.Prerequisites).ShouldAllSatisfy(static step =>
            step.Detail.ShouldBe("not attempted, because the apt sources are not as declared."));
        report.Packages.Select(static change => (change.Manager, change.Outcome)).ShouldBe([
            (PackageManagerKind.Apt, PackageChangeOutcome.Failed), (PackageManagerKind.Cargo, PackageChangeOutcome.Applied)]);
    }

    [Fact]
    public async Task A_missing_manager_does_not_hide_or_stop_the_others()
    {
        // Arrange
        using var scenario = new PackageSetupScenario("""{"apt":["example-tool"],"cargo":["example=1.2.3"]}""");
        scenario.NotOnPath = ["cargo"];
        var plan = await scenario.Plan();

        // Act
        var report = await scenario.Apply();

        // Assert
        plan.Packages.MissingTools.ShouldHaveSingleItem().Manager.ShouldBe(PackageManagerKind.Cargo);
        plan.Packages.Managers.ShouldHaveSingleItem().Changes.ShouldHaveSingleItem();
        plan.IsComplete.ShouldBeFalse();
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Applied);
        report.Remaining.Packages.ChangeCount.ShouldBe(0);
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task A_canceled_run_starts_nothing()
    {
        // Arrange
        using var repository = ConfigurationRepository.Create($$"""{"version":1,"packages":{},{{Prerequisites}}}""");
        var runner = ScriptedProcessRunner.InOrder();
        var setup = new PackageSetup(
            await PackagesConfiguration.Read(repository.Path, TestContext.Current.CancellationToken),
            new PackageSetupHost(InstallerSamples.Executables(), runner, runner, static () => new HttpClient(), repository.Path, repository.Path));

        // Act
        Func<Task> plan = async () => await setup.Plan(new CancellationToken(canceled: true));
        Func<Task> apply = async () => await setup.Apply(allowElevation: true, new CancellationToken(canceled: true));

        // Assert
        await plan.ShouldThrowAssignableTo<OperationCanceledException>();
        await apply.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public void A_host_needs_absolute_directories()
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder();
        Action home = () => _ = new PackageSetupHost(InstallerSamples.Executables(), runner, runner, static () => new HttpClient(), "home", Path.GetTempPath());
        Action root = () => _ = new PackageSetupHost(InstallerSamples.Executables(), runner, runner, static () => new HttpClient(), Path.GetTempPath(), "root");

        // Act
        var invalidHome = home.ShouldThrow<ArgumentException>();
        var invalidRoot = root.ShouldThrow<ArgumentException>();

        // Assert
        invalidHome.ParamName.ShouldBe("homeDirectory");
        invalidRoot.ParamName.ShouldBe("repositoryRoot");
    }
}
