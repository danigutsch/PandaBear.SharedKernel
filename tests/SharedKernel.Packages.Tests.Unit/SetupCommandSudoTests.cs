using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that no program of the account starts with the credentials that a setup command made <c>sudo</c> cache.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[UnsupportedOSPlatform("windows")]
public sealed class SetupCommandSudoTests
{
    private const string Forget = "/usr/bin/sudo -k";
    private const string Crate = """{"cargo":["example=1.2.3"]}""";

    [UnixTheory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task Sudo_forgets_its_credentials_before_the_next_program_starts(int exitCode)
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain(Crate);
        scenario.Provide(scenario.ToolInstaller, _ =>
        {
            scenario.ProvideTool();
            return new ProcessOutput(exitCode, string.Empty);
        });
        scenario.CacheCredentialsWith(scenario.ToolInstaller);

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.Steps.ShouldHaveSingleItem().Outcome.ShouldBe(exitCode == 0 ? PackageChangeOutcome.Applied : PackageChangeOutcome.Failed);
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Applied);
        scenario.Desktop.Host.HasCredentials.ShouldBeFalse();
        scenario.Desktop.Host.StartedWithCredentials.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task Credentials_that_stay_stop_every_later_program_of_the_account()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain(Crate);
        scenario.CacheCredentialsWith(scenario.ToolInstaller);
        scenario.Desktop.Host.Failing = Forget;

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Steps.Select(static step => step.Outcome).ShouldBe([PackageChangeOutcome.Failed, PackageChangeOutcome.Failed]);
        report.Steps[0].Detail.ShouldNotBeNull().ShouldContain("because it could elevate with them", StringComparison.Ordinal);
        report.Steps[1].Step.Phase.ShouldBe(PackageSetupPhase.Elevation);
        report.Packages.ShouldBeEmpty();
        report.Remaining.Problems.ShouldHaveSingleItem().Phase.ShouldBe(PackageSetupPhase.Elevation);
        scenario.Desktop.Host.StartedWithCredentials.ShouldBeEmpty();
        scenario.Started.ShouldBe(["tool-init -y --profile minimal"]);
    }

    [UnixFact]
    public async Task Credentials_that_stay_stop_the_next_setup_command_of_the_phase()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithSharedCondition();
        scenario.CacheCredentialsWith(scenario.InHome("create"));
        scenario.Desktop.Host.Failing = Forget;

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.Steps.Count.ShouldBe(3);
        report.Steps.ShouldAllSatisfy(static step => step.Outcome.ShouldBe(PackageChangeOutcome.Failed));
        scenario.Started.ShouldBe(["create"]);
    }

    [UnixFact]
    public async Task Credentials_that_stay_after_the_packages_are_reported_and_nothing_of_the_account_is_read_again()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithMachine();
        scenario.ProvideMachineProgram();
        scenario.Desktop.Host.Formulae.Add("vm");
        scenario.CacheCredentialsWith(scenario.Machine);
        scenario.Desktop.Host.Failing = Forget;

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Remaining.Problems.ShouldHaveSingleItem().Phase.ShouldBe(PackageSetupPhase.Elevation);
        scenario.Started[^1].ShouldBe("vm init --now");
    }

    [UnixTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_canceled_command_still_makes_sudo_forget_its_credentials(bool keepsCredentials)
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain(Crate);
        using CancellationTokenSource cancellation = new();
        scenario.Provide(scenario.ToolInstaller, _ =>
        {
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
            return new ProcessOutput(0, string.Empty);
        });
        scenario.CacheCredentialsWith(scenario.ToolInstaller);
        scenario.Desktop.Host.Failing = keepsCredentials ? Forget : null;
        var setup = await scenario.Desktop.Setup();

        // Act
        var exception = await Record.ExceptionAsync(async () => await setup.Apply(allowElevation: false, cancellation.Token));

        // Assert
        var cause = keepsCredentials ? exception.ShouldBeOfType<InvalidOperationException>().InnerException : exception;
        _ = cause.ShouldBeAssignableTo<OperationCanceledException>();
        scenario.Desktop.Host.HasCredentials.ShouldBe(keepsCredentials);
        scenario.Desktop.Host.Commands.ShouldContain(Forget);
        scenario.Desktop.Host.StartedWithCredentials.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_host_without_sudo_starts_none()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Desktop.ProgramsNamed("sudo").ShouldBeEmpty();
    }
}
