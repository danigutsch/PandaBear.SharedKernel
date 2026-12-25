namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that WinGet packages come from the community source, without elevation, and only on Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class WingetTests
{
    private const string Declaration = """{"winget":["Example.App","Example.Tool"]}""";
    private const string Mixed = """{"winget":["Example.App"],"cargo":["example=1.2.3"]}""";

    [Fact]
    public async Task Missing_packages_are_installed_by_exact_identifier_and_a_second_run_does_nothing()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows(Declaration);
        scenario.Host.Winget.Add("Another.App");
        var plan = await scenario.Plan();
        var previewed = scenario.Host.Writes.Count;

        // Act
        var report = await scenario.Apply();

        // Assert
        previewed.ShouldBe(0);
        plan.IsComplete.ShouldBeTrue();
        plan.Packages.Managers.ShouldHaveSingleItem().Changes.ShouldAllSatisfy(static change =>
            SystemPackageInstaller.Classify(PackageManagerKind.Winget, change).ShouldBe(PackageChangePrivilege.Unprivileged));
        plan.Packages.ChangeCount.ShouldBe(2);
        report.ShouldBeComplete();
        scenario.Host.Writes.ShouldBe([DesktopScenario.WingetInstall("Example.App"), DesktopScenario.WingetInstall("Example.Tool")]);
        var second = await scenario.Apply();
        second.ShouldBeComplete();
        second.Packages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_an_apply_run_accepts_the_source_agreement_for_the_list()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows("""{"winget":["Example.App"]}""");
        await scenario.Plan();
        var plannedCommands = scenario.Host.Commands.Count;

        // Act
        await scenario.Apply();

        // Assert
        scenario.Host.Commands.Take(plannedCommands).ShouldAllSatisfy(static command =>
        {
            command.ShouldStartWith("/fake/winget export --output ", StringComparison.Ordinal);
            command.ShouldEndWith(" --source winget --disable-interactivity", StringComparison.Ordinal);
        });
        scenario.Host.Commands[plannedCommands].ShouldEndWith(" --source winget --disable-interactivity --accept-source-agreements", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_list_is_written_to_a_private_directory_that_is_removed()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows("""{"winget":["Example.App"]}""");

        // Act
        await scenario.Plan();

        // Assert
        var export = scenario.Host.Runs.ShouldHaveSingleItem().ArgumentList[2];
        Path.IsPathFullyQualified(export).ShouldBeTrue();
        Directory.Exists(Path.GetDirectoryName(export)).ShouldBeFalse();
    }

    [Fact]
    public async Task Identifiers_are_compared_without_case_for_this_manager_only()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows("""{"winget":["example.APP"],"cargo":["Example=1.2.3"]}""");
        scenario.Host.Winget.AddRange(["Example.App", "EXAMPLE.app"]);
        scenario.Host.Crates.Add("example v1.2.3");

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Packages.Managers.Select(static manager => (manager.Manager, manager.Changes.Count))
            .ShouldBe([(PackageManagerKind.Cargo, 1), (PackageManagerKind.Winget, 0)]);
    }

    [Fact]
    public void One_identifier_in_two_spellings_is_declared_twice()
    {
        // Act
        var winget = DeclaredPackages.Create(PackageFactory.Declare((PackageManagerKind.Winget, ["Example.App", "example.app"])));
        var npm = DeclaredPackages.Create(PackageFactory.Declare((PackageManagerKind.Npm, ["Example", "example"])));

        // Assert
        winget.ErrorDetails.ShouldNotBeNull().ValidationErrors.ShouldNotBeNull().Values.SelectMany(static errors => errors)
            .ShouldBe(["Example.App and example.app are the same WinGet package."]);
        npm.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task An_elevated_run_never_starts_winget_and_the_other_managers_still_run()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows(Mixed);
        scenario.IsElevated = true;

        // Act
        var report = await scenario.Apply(allowElevation: true);

        // Assert
        report.IsComplete.ShouldBeFalse();
        var refused = report.Remaining.Packages.MissingTools.ShouldHaveSingleItem();
        refused.Manager.ShouldBe(PackageManagerKind.Winget);
        refused.Detail.ShouldBe("WinGet is refused in an elevated process; run again without elevation.");
        scenario.Host.Commands.ShouldNotContain(static command => command.Contains("winget", StringComparison.Ordinal));
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Applied);
    }

    [Theory]
    [InlineData("linux-x64")]
    [InlineData("osx-arm64")]
    public async Task Another_system_reports_only_this_manager_and_still_plans_the_others(string platform)
    {
        // Arrange
        using var scenario = new DesktopScenario(Mixed) { Platform = platform };

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.IsComplete.ShouldBeFalse();
        plan.Packages.MissingTools.ShouldHaveSingleItem().Detail.ShouldBe($"WinGet needs Windows, and this host is {platform}.");
        plan.Packages.Managers.ShouldHaveSingleItem().Changes.ShouldHaveSingleItem().Requirement.Name.Value.ShouldBe("example");
    }

    [Fact]
    public async Task A_missing_program_is_reported_like_that_of_another_manager()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows(Mixed);
        scenario.NotOnPath = ["winget"];

        // Act
        var plan = await scenario.Plan();

        // Assert
        var missing = plan.Packages.MissingTools.ShouldHaveSingleItem();
        missing.Executable.ShouldBe("winget");
        missing.Detail.ShouldBeNull();
    }

    [Theory]
    [InlineData("""{"Sources":[{"Packages":[],"SourceDetails":{"Name":"winget","Identifier":"Another.Source","Argument":"https://cdn.winget.microsoft.com/cache"}}]}""", "from another source")]
    [InlineData("""{"Sources":[{"Packages":[],"SourceDetails":{"Name":"winget","Identifier":"Microsoft.Winget.Source_8wekyb3d8bbwe","Argument":"https://mirror.example/cache"}}]}""", "from another source")]
    [InlineData("""{"Sources":[{"Packages":[]}]}""", "cannot be read")]
    [InlineData("""{"Sources":[{},{}]}""", "more than one source")]
    [InlineData("""{"Sources":[{"Packages":[{"PackageIdentifier":7}],"SourceDetails":{"Name":"winget","Identifier":"Microsoft.Winget.Source_8wekyb3d8bbwe","Argument":"https://cdn.winget.microsoft.com/cache"}}]}""", "cannot be read")]
    [InlineData("""{"Sources":[{"Packages":[{"PackageIdentifier":"bad name"}],"SourceDetails":{"Name":"winget","Identifier":"Microsoft.Winget.Source_8wekyb3d8bbwe","Argument":"https://cdn.winget.microsoft.com/cache"}}]}""", "cannot be read")]
    [InlineData("""{"Sources":[],"Sources":[]}""", "cannot be read")]
    [InlineData("{}", "cannot be read")]
    [InlineData("[]", "cannot be read")]
    [InlineData("not json", "cannot be read")]
    public async Task A_list_that_is_not_from_the_community_source_is_refused_and_nothing_is_installed(string export, string reason)
    {
        // Arrange
        using var scenario = DesktopScenario.Windows(Declaration);
        scenario.Host.WingetExport = export;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.Packages.Managers.ShouldHaveSingleItem().Error.ShouldNotBeNull().ShouldContain(reason, StringComparison.Ordinal);
        scenario.Host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_host_without_a_package_of_the_source_has_an_empty_list()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows(Declaration);
        scenario.Host.WingetExport = """{"Sources":[]}""";

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.IsComplete.ShouldBeTrue();
        plan.Packages.ChangeCount.ShouldBe(2);
    }

    [Fact]
    public async Task An_oversized_list_is_refused()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows(Declaration);
        scenario.Host.WingetExport = new string(' ', 4 * 1024 * 1024) + "{}";

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Packages.Managers.ShouldHaveSingleItem().Error.ShouldNotBeNull().ShouldContain("too large", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_list_is_an_error_of_the_manager()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows(Declaration);
        scenario.Host.Failing = "winget export";

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Packages.Managers.ShouldHaveSingleItem().Error.ShouldBe("winget failed with exit code 1. synthetic failure");
    }

    [Fact]
    public async Task A_failed_installation_does_not_stop_the_next_one_and_stays_pending()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows(Declaration);
        scenario.Host.Failing = "--id Example.App";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Packages.Select(static change => change.Outcome).ShouldBe([PackageChangeOutcome.Failed, PackageChangeOutcome.Applied]);
        report.Remaining.Packages.ChangeCount.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_is_refused_when_the_declaration_is_read()
    {
        // Arrange
        using var scenario = DesktopScenario.Windows("""{"winget":["Example.App","Example.Tool=1.2.3"]}""");

        // Act
        Func<Task> act = scenario.Plan;
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("$.packages.winget[1] must be a package identifier without a version, because WinGet reports no installed version", StringComparison.Ordinal);
        scenario.Host.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Example.App", PackageChangePrivilege.Unprivileged)]
    [InlineData("Example++.App.2015+.x64", PackageChangePrivilege.Unprivileged)]
    [InlineData("@example/app.x", PackageChangePrivilege.Unsupported)]
    [InlineData("example", PackageChangePrivilege.Unsupported)]
    [InlineData("Example..App", PackageChangePrivilege.Unsupported)]
    public void Only_an_identifier_is_installed(string name, PackageChangePrivilege expected)
    {
        // Arrange
        var change = new PackageChange(PackageChangeKind.Install, PackageFactory.Require(name));

        // Act
        var privilege = SystemPackageInstaller.Classify(PackageManagerKind.Winget, change);

        // Assert
        privilege.ShouldBe(expected);
    }
}
