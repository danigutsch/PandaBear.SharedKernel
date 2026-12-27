using SharedKernel.Convergence;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that no other program of the account starts with the credentials that Homebrew made <c>sudo</c> cache.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class HomebrewSudoTests
{
    [Fact]
    public async Task No_program_after_homebrew_starts_with_its_credentials()
    {
        // Arrange
        using var scenario = DesktopScenario.WithBrewSudo();

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue();
        scenario.Host.StartedWithCredentials.ShouldBeEmpty();
        scenario.Host.HasCredentials.ShouldBeFalse();
        scenario.Host.Commands.SkipWhile(static command => !command.Contains("brew install", StringComparison.Ordinal))
            .ShouldContain(static command => command.StartsWith("/fake/pwsh", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Credentials_that_stay_after_homebrew_stop_the_programs_of_the_account()
    {
        // Arrange
        using var scenario = DesktopScenario.WithBrewSudo();
        var setup = await scenario.Setup();
        PackagesStep step = new(setup, allowElevation: false);
        scenario.Host.Installing = () => scenario.Host.Failing = "sudo -k";

        // Act
        var report = await StepRuns.Apply(allowElevation: false, StepRuns.Idle("externals", static () => { }), step);

        // Assert
        scenario.Host.HasCredentials.ShouldBeTrue();
        scenario.Host.StartedWithCredentials.ShouldBeEmpty();
        report.IsComplete.ShouldBeFalse();
        var remaining = report.Steps[1].Remaining.ShouldNotBeNull();
        remaining.Kind.ShouldBe(ObservationKind.Blocked);
        remaining.Reason.ShouldNotBeNull().ShouldContain("because it could elevate with them", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Credentials_from_before_the_homebrew_phase_stop_the_packages()
    {
        // Arrange
        using var scenario = DesktopScenario.WithBrewSudo();
        scenario.Host.Failing = "sudo -k";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps[^1].Detail.ShouldNotBeNull().ShouldContain("synthetic failure", StringComparison.Ordinal);
        report.Remaining.Problems.ShouldContain(static problem => problem.Phase == PackageSetupPhase.Elevation);
        scenario.Host.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_run_that_is_canceled_in_homebrew_still_makes_sudo_forget_its_credentials(bool keepsCredentials)
    {
        // Arrange
        using var scenario = DesktopScenario.WithBrewSudo();
        using CancellationTokenSource cancellation = new();
        var setup = await scenario.Setup();
        scenario.Host.Installing = () =>
        {
            scenario.Host.Failing = keepsCredentials ? "sudo -k" : null;
            cancellation.Cancel();
        };

        // Act
        var exception = await Record.ExceptionAsync(async () => await setup.Apply(allowElevation: true, cancellation.Token));

        // Assert
        var cause = keepsCredentials ? exception.ShouldBeOfType<InvalidOperationException>().InnerException : exception;
        _ = cause.ShouldBeAssignableTo<OperationCanceledException>();
        scenario.Host.HasCredentials.ShouldBe(keepsCredentials);
        scenario.Host.StartedWithCredentials.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_sudo_that_cannot_elevate_has_nothing_to_forget()
    {
        // Arrange
        using var scenario = DesktopScenario.WithBrewSudo("81ed");
        scenario.Host.Failing = "sudo -k";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue();
        scenario.Host.Commands.ShouldNotContain("/usr/bin/sudo -k");
    }

    [Fact]
    public async Task A_plan_never_starts_sudo()
    {
        // Arrange
        using var scenario = DesktopScenario.WithBrewSudo();

        // Act
        _ = await scenario.Plan();

        // Assert
        scenario.Host.Commands.ShouldNotContain(static command => command.StartsWith("/usr/bin/sudo", StringComparison.Ordinal));
    }
}
