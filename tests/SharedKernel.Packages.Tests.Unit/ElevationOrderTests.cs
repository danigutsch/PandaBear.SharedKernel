namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that every elevated program of a run ends before a program of the account starts, and that sudo then forgets its credentials.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class ElevationOrderTests
{
    private const string Forget = "sudo -k";
    private const string Packages =
        """{"apt":["example-tool"],"snap":["example-app"],"flatpak":["org.example.App"],"cargo":["example=1.2.3"],"npm":["example-cli=1.2.3"]}""";

    private const string Sections = """
        "installation":{"npm":"mise"},"prerequisites":{"apt":["flatpak","snapd"]},
        "sources":{"flatpak":[{"name":"apps","url":"https://apps.example.com/repo/apps.flatpakrepo"}]},
        "snapConnections":[{"snap":"tool","plug":"network"}],"mise":{"tools":[{"name":"node","version":"24"}]},
        "powershellModules":[{"name":"Example","minimumVersion":"1.0.0","repository":"PSGallery"}]
        """;

    private static readonly string[] Installers = ["mise use", "cargo-binstall", "npm install", "Install-PSResource"];

    [Fact]
    public async Task Elevated_programs_run_first_and_sudo_forgets_its_credentials_before_any_installer_of_the_account()
    {
        // Arrange
        using var scenario = new PackageSetupScenario(Packages, Sections);

        // Act
        await scenario.Apply();

        // Assert
        var commands = scenario.Host.Commands.ToList();
        var forget = commands.IndexOf(Forget);
        commands.Count(static command => command == Forget).ShouldBe(1, string.Join('\n', commands));
        var elevated = scenario.Host.Elevated.Select(static command => string.Join(' ', command.Split(' ').Skip(1))).ToArray();
        elevated.ShouldBe([
            "/usr/bin/apt-get --no-remove -y install -- flatpak",
            "/usr/bin/apt-get --no-remove -y install -- snapd",
            "/usr/bin/flatpak remote-add --system -- apps https://apps.example.com/repo/apps.flatpakrepo",
            "/usr/bin/apt-get --no-remove -y install -- example-tool",
            "/usr/bin/flatpak install --system --noninteractive flathub org.example.App",
            "/usr/bin/snap install example-app",
            "/usr/bin/snap connect tool:network",
        ]);
        commands.FindLastIndex(static command => command.StartsWith("sudo /", StringComparison.Ordinal)).ShouldBeLessThan(forget);
        commands.Take(forget).ShouldNotContain(static command => command.StartsWith("/fake/", StringComparison.Ordinal), "No program that the account can change runs while sudo remembers the password.");
        var installers = Installers.Select(installer => commands.FindIndex(command => command.Contains(installer, StringComparison.Ordinal))).ToArray();
        installers.ShouldAllSatisfy(index => index.ShouldBeGreaterThan(forget));
        installers.ShouldBe([.. installers.Order()]);
    }

    [Fact]
    public async Task A_run_canceled_during_an_elevated_phase_still_makes_sudo_forget_its_credentials()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithVendorSource();
        using var cancellation = new CancellationTokenSource();
        scenario.Host.BeforeCopy = _ => cancellation.Cancel();
        Func<Task> apply = async () => await scenario.ApplyUntil(cancellation.Token);

        // Act
        var exception = await apply.ShouldThrow<OperationCanceledException>();

        // Assert
        exception.CancellationToken.ShouldBe(cancellation.Token);
        scenario.Host.Commands[^1].ShouldBe(Forget);
    }

    [Fact]
    public async Task Credentials_that_stay_after_a_failure_are_reported_with_that_failure()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithVendorSource();
        scenario.Host.BeforeCopy = static _ => throw new InvalidDataException("synthetic damage");
        scenario.Host.Failing = Forget;
        Func<Task> apply = async () => await scenario.Apply();

        // Act
        var exception = await apply.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("Run sudo -k", StringComparison.Ordinal);
        exception.Message.ShouldContain("synthetic damage", StringComparison.Ordinal);
        exception.InnerException.ShouldBeOfType<InvalidDataException>();
    }

    [Fact]
    public async Task Credentials_are_forgotten_when_the_status_of_sudo_cannot_be_read()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithVendorSource();
        scenario.Host.Failing = "-- /usr/bin/sudo";

        // Act
        await scenario.Apply();

        // Assert
        scenario.Host.Commands.ShouldContain(Forget);
    }

    [Fact]
    public async Task A_canceled_run_reports_credentials_that_sudo_does_not_forget()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithVendorSource();
        using var cancellation = new CancellationTokenSource();
        scenario.Host.BeforeCopy = _ => cancellation.Cancel();
        scenario.Host.Failing = Forget;
        Func<Task> apply = async () => await scenario.ApplyUntil(cancellation.Token);

        // Act
        var exception = await apply.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("sudo failed with exit code 1", StringComparison.Ordinal);
        exception.Message.ShouldContain("Run sudo -k", StringComparison.Ordinal);
        exception.InnerException.ShouldBeOfType<OperationCanceledException>();
    }

    [Fact]
    public async Task Without_an_elevated_step_sudo_is_not_started()
    {
        // Arrange
        using var scenario = new PackageSetupScenario("""{"cargo":["example=1.2.3"]}""");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Applied);
        scenario.Host.Commands.ShouldNotContain(static command => command.StartsWith("sudo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Refused_elevation_starts_no_sudo_and_the_account_steps_still_run()
    {
        // Arrange
        using var scenario = new PackageSetupScenario(Packages, Sections);

        // Act
        await scenario.Apply(allowElevation: false);

        // Assert
        scenario.Host.Commands.ShouldNotContain(static command => command.StartsWith("sudo", StringComparison.Ordinal));
        Installers.ShouldAllSatisfy(installer => scenario.Host.Commands.ShouldContain(command => command.Contains(installer, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Without_sudo_there_are_no_credentials_to_forget()
    {
        // Arrange
        using var scenario = new PackageSetupScenario("""{"apt":["example-tool"],"cargo":["example=1.2.3"]}""");
        scenario.Host.Remove("/usr/bin/sudo");

        // Act
        await scenario.Apply();

        // Assert
        scenario.Host.Commands.ShouldNotContain(Forget);
        scenario.Host.Commands.ShouldContain(static command => command.Contains("cargo-binstall", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Credentials_that_sudo_does_not_forget_block_every_installer_of_the_account()
    {
        // Arrange
        using var scenario = new PackageSetupScenario(Packages, Sections);
        scenario.Host.Failing = Forget;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        var failed = report.Steps.ShouldHaveSingleItem(static step => step.Outcome == PackageChangeOutcome.Failed);
        failed.Detail.ShouldNotBeNull().ShouldContain("sudo failed with exit code 1", StringComparison.Ordinal);
        Installers.ShouldAllSatisfy(installer => scenario.Host.Commands.ShouldNotContain(command => command.Contains(installer, StringComparison.Ordinal)));
        scenario.Host.Commands.ShouldNotContain(static command => command.StartsWith("/fake/", StringComparison.Ordinal));
        report.Remaining.Problems.ShouldHaveSingleItem().Phase.ShouldBe(PackageSetupPhase.Elevation);
    }

    [Theory]
    [InlineData("/usr/bin/sudo")]
    [InlineData("/usr/bin/apt-cache")]
    public async Task A_path_that_mise_prints_for_npm_never_redirects_another_program(string printed)
    {
        // Arrange
        using var scenario = new PackageSetupScenario(
            """{"apt":["example-tool"],"npm":["example-cli=1.2.3"]}""", """ "installation":{"npm":"mise"}""");
        scenario.Host.Which["npm"] = printed;

        // Act
        await scenario.Apply();

        // Assert
        scenario.Host.Elevated.ShouldBe(["sudo /usr/bin/apt-get --no-remove -y install -- example-tool"]);
        scenario.Host.Runs.ShouldNotContain(run => run.FileName == "/fake/mise" && run.ArgumentList.Contains(printed));
    }
}
