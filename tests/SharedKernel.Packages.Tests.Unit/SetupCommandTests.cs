using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests when a declared setup command is needed, when it runs, and what stops it.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[UnsupportedOSPlatform("windows")]
public sealed class SetupCommandTests
{
    private const string OutputStartsWith = ""","outputStartsWith":"ready" """;
    private const string HasOutput = ""","hasOutput":true""";

    [UnixFact]
    public async Task A_missing_program_below_the_home_directory_is_provided_before_the_packages_and_only_once()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain("""{"cargo":["example=1.2.3"]}""");
        var plan = await scenario.Desktop.Plan();
        var startedByPlan = scenario.Started;

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        plan.ShouldHavePending(SetupCommandScenario.InstallToolchain);
        var step = plan.Steps.ShouldHaveSingleItem();
        step.Phase.ShouldBe(PackageSetupPhase.BeforePackages);
        step.Privilege.ShouldBe(PackageChangePrivilege.Unprivileged);
        startedByPlan.ShouldBeEmpty();
        report.ShouldBeComplete();
        scenario.Started.ShouldBe(["tool-init -y --profile minimal", "tool --version", "tool --version"]);
        var commands = scenario.Desktop.Host.Commands.ToList();
        commands.FindIndex(static command => command.Contains("tool-init", StringComparison.Ordinal))
            .ShouldBeLessThan(commands.FindIndex(static command => command.Contains("cargo-binstall", StringComparison.Ordinal)));
        var second = await scenario.Desktop.Apply();
        second.ShouldBeComplete();
        second.Steps.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_machine_is_created_after_the_package_that_provides_its_program()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithMachine();
        var plan = await scenario.Desktop.Plan();

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        plan.ShouldHavePending($"run the setup command machine: {scenario.Machine} init --now");
        plan.Steps.ShouldHaveSingleItem().Phase.ShouldBe(PackageSetupPhase.AfterPackages);
        report.ShouldBeComplete();
        scenario.Started.ShouldBe(["vm list --quiet", "vm list --quiet", "vm init --now", "vm list --quiet", "vm list --quiet"]);
        scenario.Machines.ShouldBe(["default"]);
    }

    [UnixFact]
    public async Task An_inventory_that_fails_is_unreadable_and_creates_nothing()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithMachine();
        scenario.ProvideMachineProgram();
        scenario.Desktop.Host.Formulae.Add("vm");
        scenario.Desktop.Host.Failing = "vm list";

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.Steps.ShouldBeEmpty();
        var problem = report.Remaining.Problems.ShouldHaveSingleItem();
        problem.Phase.ShouldBe(PackageSetupPhase.AfterPackages);
        problem.Message.ShouldBe($"machine: {scenario.Machine} failed with exit code 1. synthetic failure");
        scenario.Machines.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("", 0, "", 0)]
    [InlineData("", 1, "ready", 1)]
    [InlineData(OutputStartsWith, 0, "ready 1.0", 0)]
    [InlineData(OutputStartsWith, 0, "not ready", 1)]
    [InlineData(OutputStartsWith, 1, "ready 1.0", 1)]
    [InlineData(HasOutput, 0, "item\n", 0)]
    [InlineData(HasOutput, 0, " \n", 1)]
    public async Task The_exit_code_and_the_output_decide_whether_the_command_is_needed(string condition, int exitCode, string output, int pending)
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithCondition(condition);
        scenario.Provide(scenario.InHome("check"), _ => new ProcessOutput(exitCode, output));

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.Problems.ShouldBeEmpty();
        plan.Steps.Count.ShouldBe(pending);
        scenario.Started.ShouldBe(["check"]);
    }

    [UnixTheory]
    [InlineData("")]
    [InlineData(OutputStartsWith)]
    [InlineData(HasOutput)]
    public async Task A_check_that_a_signal_ended_is_unreadable(string condition)
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithCondition(condition);
        scenario.Provide(scenario.InHome("check"), static _ => new ProcessOutput(137, string.Empty));

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.ShouldBeBlocked("state: ~/check failed with exit code 137.");
    }

    [UnixTheory]
    [InlineData("")]
    [InlineData(OutputStartsWith)]
    [InlineData(HasOutput)]
    public async Task A_check_that_exceeds_its_time_is_unreadable(string condition)
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithCondition(condition);
        scenario.Provide(scenario.InHome("check"), static _ => throw new TimeoutException("synthetic timeout"));

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.ShouldBeBlocked("state: ~/check could not run: synthetic timeout");
    }

    [UnixFact]
    public async Task A_command_that_fails_is_reported_and_the_packages_are_still_installed()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain("""{"cargo":["example=1.2.3"]}""");
        scenario.Provide(scenario.ToolInstaller, static _ => new ProcessOutput(3, "progress", "no\u001b[31m space\nmore"));

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.ShouldHaveFailedStep("~/.bootstrap/tool-init failed with exit code 3. no [31m space");
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Applied);
        report.Remaining.ShouldHavePending(SetupCommandScenario.InstallToolchain);
    }

    [UnixFact]
    public async Task A_command_that_succeeds_without_an_effect_fails_its_step()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        scenario.Provide(scenario.ToolInstaller, static _ => new ProcessOutput(0, "done"));

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.ShouldHaveFailedStep("~/.bootstrap/tool-init ended successfully, but the condition of toolchain is still not met.");
    }

    [UnixFact]
    public async Task A_check_that_cannot_be_read_after_the_command_fails_the_step()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        scenario.Provide(scenario.ToolInstaller, _ =>
        {
            scenario.Provide(scenario.Tool, static _ => throw new TimeoutException("synthetic timeout"));
            return new ProcessOutput(0, string.Empty);
        });

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.ShouldHaveFailedStep("toolchain: ~/.tool/bin/tool could not run: synthetic timeout");
    }

    [UnixFact]
    public async Task A_missing_installer_fails_its_step()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        File.Delete(scenario.ToolInstaller);

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.ShouldHaveFailedStep("toolchain: ~/.bootstrap/tool-init does not exist.");
        scenario.Started.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task An_absolute_program_that_no_package_provided_stops_the_command()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithMachine();
        scenario.Desktop.Host.Installing = static () => { };

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.ShouldHaveFailedStep($"machine: {scenario.Machine} does not exist, so the state cannot be read and nothing was run.");
        scenario.Started.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task An_inventory_without_its_program_is_unreadable_also_below_the_home_directory()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithCondition(HasOutput);

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.ShouldHaveFailedStep("state: ~/check does not exist, so the state cannot be read and nothing was run.");
        scenario.Started.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_homebrew_that_a_command_installed_is_checked_before_a_package_is_installed()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithHomebrewInstaller();

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        scenario.Desktop.Host.Writes.ShouldBeEmpty();
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Failed);
        report.Remaining.Problems.ShouldHaveSingleItem().Message.ShouldBe("telnet is forbidden and installed; remove it before Homebrew is used.");
    }

    [UnixFact]
    public async Task A_condition_that_an_earlier_command_met_is_not_established_again()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithSharedCondition();

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.ShouldBeComplete();
        report.Steps.Count.ShouldBe(2);
        scenario.Started.Count(static command => command == "create").ShouldBe(1);
    }

    [UnixFact]
    public async Task An_elevated_run_starts_no_setup_command()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        scenario.ProvideTool();
        scenario.Desktop.IsElevated = true;

        // Act
        var report = await scenario.Desktop.Apply(allowElevation: true);

        // Assert
        report.Steps.ShouldBeEmpty();
        report.Remaining.Problems.ShouldContain(static problem =>
            problem.Phase == PackageSetupPhase.BeforePackages && problem.Message == "setup commands are refused in an elevated process; run again without elevation: toolchain.");
        scenario.Started.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task Windows_has_no_setup_commands()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        scenario.Desktop.Platform = "win-x64";

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.Problems.ShouldContain(static problem => problem.Message == "setup commands need Linux or macOS, and this host is win-x64: toolchain.");
        plan.Steps.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task Without_a_home_directory_a_program_below_it_is_unreadable()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        scenario.Desktop.HostHome = "/";

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.Problems.ShouldContain(static problem => problem.Message == "toolchain: ~/.tool/bin/tool is not used, because the home directory is unknown.");
        plan.Steps.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task The_programs_run_in_the_home_directory_without_the_forge_tokens_of_the_caller()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();

        // Act
        await scenario.Desktop.Apply();

        // Assert
        var runs = scenario.Desktop.Host.Runs.Where(run => scenario.Desktop.Host.Programs.ContainsKey(run.FileName)).ToArray();
        runs.ShouldNotBeEmpty();
        runs.ShouldAllSatisfy(run =>
        {
            run.WorkingDirectory.ShouldBe(scenario.Desktop.Home);
            run.UseShellExecute.ShouldBeFalse();
            run.Environment["LC_ALL"].ShouldBe("C");
            ProcessEnvironment.ForgeTokenVariableNames.ShouldAllSatisfy(name => run.Environment.ContainsKey(name).ShouldBeFalse());
        });
    }

    [UnixFact]
    public async Task A_plan_of_one_manager_starts_no_setup_command()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain("""{"cargo":["example=1.2.3"]}""");
        scenario.ProvideTool();
        var setup = await scenario.Desktop.Setup();

        // Act
        var plan = await setup.Plan(PackageManagerKind.Cargo, TestContext.Current.CancellationToken);

        // Assert
        plan.Steps.ShouldBeEmpty();
        plan.PendingCount.ShouldBe(1);
        scenario.Started.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_command_of_a_prefix_that_an_excluded_account_owns_is_left_out()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithMachineOfExcludedAccount();

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.ShouldBeSettled();
        plan.ExcludedHomebrewOwner.ShouldBe("example-service");
        scenario.Started.ShouldBeEmpty();
    }
}
