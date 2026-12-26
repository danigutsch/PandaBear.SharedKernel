using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the use of a Homebrew whose prefix belongs to a declared service account or to an excluded account.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[Collection(DecoderEnvironmentGroup.Name)]
public sealed class HomebrewServiceTests
{
    private const string Sudo = "/usr/bin/sudo";
    private const string Brew = "/opt/homebrew/bin/brew";
    private const string AsService = Sudo + " -k -n -H -u example-service -- " + Brew + " ";
    private const string Declaration = """{"brew":["example-tool"]}""";
    private const string Service = "\"brew\":{\"serviceOwner\":\"example-service\",\"disableAnalytics\":true}";
    private const string Excluded = "\"brew\":{\"excludedOwner\":\"example-service\",\"disableAnalytics\":true}";

    [Fact]
    public async Task Another_account_runs_every_command_of_the_service_owner_through_sudo()
    {
        // Arrange
        using var variable = new EnvironmentVariableScope("EXAMPLE_SECRET", "inherited");
        using var scenario = DesktopScenario.ServiceOwned(Service, Declaration);
        scenario.Host.Analytics = "InfluxDB analytics are enabled.\n";
        var plan = await scenario.Plan();
        var previewed = scenario.Host.Writes.Count;

        // Act
        var report = await scenario.Apply();

        // Assert
        previewed.ShouldBe(0);
        plan.PendingCount.ShouldBe(2);
        report.ShouldBeComplete();
        scenario.Host.Writes.ShouldBe([AsService + "analytics off", AsService + "bundle install --no-upgrade --file=-"]);
        scenario.Host.Inputs.ShouldBe([string.Empty, "brew \"example-tool\"\n"]);
        scenario.Host.Runs.Select(static run => run.FileName).Distinct().ShouldBe(["/usr/bin/id", "/usr/bin/stat", Sudo], "The account never starts brew itself.");
        scenario.Host.Runs.Where(static run => run.FileName == Sudo).ShouldAllSatisfy(static run =>
        {
            run.Environment.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["LC_ALL", "PATH"]);
            run.Environment["PATH"].ShouldBe("/usr/bin:/bin:/usr/sbin:/sbin");
            run.WorkingDirectory.ShouldBe("/", "The service account may not be able to enter the directory of the caller.");
            run.RedirectStandardInput.ShouldBeTrue("sudo and brew never read the terminal.");
        });
    }

    [Fact]
    public async Task The_service_owner_itself_runs_brew_without_sudo()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Service, Declaration);
        scenario.Host.Account = "502";
        scenario.Host.Owners[scenario.Home] = "502";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Writes.ShouldBe([Brew + " install --formula example-tool"]);
        scenario.Host.Runs.ShouldNotContain(static run => run.FileName == Sudo);
    }

    [Theory]
    [InlineData("501", "501", "/opt/homebrew or /opt/homebrew/bin/brew does not belong to the declared owner example-service, so Homebrew is not used.")]
    [InlineData("502", "501", "/opt/homebrew or /opt/homebrew/bin/brew does not belong to the declared owner example-service, so Homebrew is not used.")]
    [InlineData("503", "503", "/opt/homebrew or /opt/homebrew/bin/brew does not belong to the declared owner example-service, so Homebrew is not used.")]
    public async Task A_prefix_that_the_service_account_does_not_own_is_never_used(string prefixOwner, string programOwner, string expected)
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Service, Declaration);
        scenario.Host.Owners[DesktopScenario.Prefix] = prefixOwner;
        scenario.Host.Owners[Brew] = programOwner;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldNeverStartHomebrew(scenario, expected);
    }

    [Theory]
    [InlineData(null, "The account example-service could not be determined. id failed with exit code 1. no such user")]
    [InlineData("0", "Homebrew never runs as root; run again as the account that owns it.")]
    [InlineData("example", "The account example-service could not be determined.")]
    public async Task A_missing_or_root_service_account_is_refused(string? identity, string expected)
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Service, Declaration);
        scenario.Host.AccountIds.Remove("example-service");
        if (identity is not null)
        {
            scenario.Host.AccountIds["example-service"] = identity;
        }

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldNeverStartHomebrew(scenario, expected);
    }

    [Fact]
    public async Task The_home_directory_of_another_account_is_refused_with_a_service_owner_too()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Service, Declaration);
        scenario.Host.Owners[scenario.Home] = "502";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldNeverStartHomebrew(scenario, $"The home directory {scenario.Home} does not belong to the current account, so Homebrew is not used.");
    }

    [Fact]
    public async Task A_denied_grant_stops_before_a_change_and_never_falls_back_to_the_account()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Service, Declaration);
        scenario.Host.Failing = Sudo;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Remaining.Problems.ShouldHaveSingleItem().Message.ShouldBe("brew failed with exit code 1. synthetic failure");
        scenario.Host.Writes.ShouldBeEmpty();
        scenario.Host.Runs.ShouldNotContain(static run => run.FileName == Brew);
    }

    [Fact]
    public async Task A_failed_installation_as_the_service_account_stays_pending()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Service, Declaration);
        scenario.Host.Failing = "bundle install";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Failed);
        report.Remaining.Packages.ChangeCount.ShouldBe(1);
    }

    [Fact]
    public async Task Only_the_commands_that_the_setup_needs_run_as_the_service_account()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Service, Declaration);
        var programs = await PackagePrograms.Select(await scenario.Configuration(), scenario.CreateHost(), TestContext.Current.CancellationToken);
        var runner = programs.Wrap(scenario.Host);
        Func<Task> run = async () => await runner.Run(new ProcessStartInfo(Brew, ["uninstall", "example-tool"]), null, TestContext.Current.CancellationToken);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("brew does not run with these arguments as the service account.");
        scenario.Host.Runs.ShouldNotContain(static start => start.FileName == Sudo);
    }

    [Fact]
    public async Task The_prefix_of_the_service_account_supplies_no_program_to_the_account()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Service, Declaration);

        // Act
        var programs = await PackagePrograms.Select(await scenario.Configuration(), scenario.CreateHost(), TestContext.Current.CancellationToken);

        // Assert
        programs.Find("pwsh").ShouldBe("/fake/pwsh");
        programs.Find("brew").ShouldBe(Brew);
    }

    [Fact]
    public async Task A_prefix_of_the_excluded_account_leaves_homebrew_out_and_the_other_managers_in()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Excluded, """{"brew":["example-tool"],"cargo":["example=1.2.3"]}""");
        scenario.Host.Analytics = "InfluxDB analytics are enabled.\n";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        report.Remaining.ExcludedHomebrewOwner.ShouldBe("example-service");
        report.Remaining.Packages.DeclaredCount.ShouldBe(1);
        scenario.Host.Writes.ShouldHaveSingleItem().ShouldContain("cargo-binstall", StringComparison.Ordinal);
        scenario.Host.Runs.ShouldNotContain(static run => run.FileName is Sudo or Brew);
    }

    [Fact]
    public async Task An_excluded_account_does_not_change_the_use_of_an_own_prefix()
    {
        // Arrange
        using var scenario = new DesktopScenario(Declaration, Excluded);

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        report.Remaining.ExcludedHomebrewOwner.ShouldBeNull();
        scenario.Host.Writes.ShouldBe([Brew + " install --formula example-tool"]);
    }

    [Fact]
    public async Task The_excluded_account_itself_never_uses_homebrew()
    {
        // Arrange
        using var scenario = new DesktopScenario(Declaration, Excluded);
        scenario.Host.AccountName = "example-service";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldNeverStartHomebrew(scenario, "The declaration excludes the current account example-service, so Homebrew is not used.");
    }

    [Theory]
    [InlineData("503", "502")]
    [InlineData("502", null)]
    public async Task A_prefix_of_a_third_account_is_a_problem_with_an_excluded_account(string prefixOwner, string? excluded)
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Excluded, Declaration);
        scenario.Host.Owners[DesktopScenario.Prefix] = prefixOwner;
        scenario.Host.AccountIds.Clear();
        if (excluded is not null)
        {
            scenario.Host.AccountIds["example-service"] = excluded;
        }

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldNeverStartHomebrew(scenario, "/opt/homebrew or /opt/homebrew/bin/brew does not belong to the current account, so Homebrew is not used.");
    }

    [Fact]
    public async Task An_unknown_name_of_the_account_is_a_problem_with_an_excluded_account()
    {
        // Arrange
        using var scenario = new DesktopScenario(Declaration, Excluded);
        scenario.Host.AccountName = string.Empty;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldNeverStartHomebrew(scenario, "The name of the current account could not be determined.");
    }

    [Fact]
    public async Task A_plan_of_another_manager_does_not_mention_the_excluded_account()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(Excluded, """{"brew":["example-tool"],"cargo":["example=1.2.3"]}""");
        var setup = await scenario.Setup();

        // Act
        var plan = await setup.Plan(PackageManagerKind.Cargo, TestContext.Current.CancellationToken);

        // Assert
        plan.ExcludedHomebrewOwner.ShouldBeNull();
    }

    [Fact]
    public async Task A_service_owner_cannot_install_casks()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned("""
            "brew":{"serviceOwner":"example-service","casks":["example-tool"]}
            """, Declaration);
        Func<Task> read = async () => await scenario.Configuration();

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("$.brew.casks must be empty with $.brew.serviceOwner", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_default_input_reaches_the_program_and_its_exit_code_comes_back()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var input = Encoding.UTF8.GetBytes("brew \"example-tool\"\n");

        // Act
        var echoed = await PackageSetupHost.RunBoundedWithInput(new ProcessStartInfo("/bin/cat"), input, token);
        var refused = await PackageSetupHost.RunBoundedWithInput(new ProcessStartInfo("/bin/sh", ["-c", "exit 7"]), ReadOnlyMemory<byte>.Empty, token);

        // Assert
        echoed.ExitCode.ShouldBe(0);
        echoed.StandardOutput.ShouldBe("brew \"example-tool\"\n");
        refused.ExitCode.ShouldBe(7);
    }
}
