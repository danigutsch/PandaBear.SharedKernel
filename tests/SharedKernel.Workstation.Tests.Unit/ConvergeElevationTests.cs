using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.ConvergeScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests when <see cref="WorkstationConverge"/> elevates, and that <c>sudo</c> forgets its credentials on every path.</summary>
[Trait(TestTraitNames.CapabilityName, "Converge")]
[SupportedOSPlatform("linux")]
public sealed class ConvergeElevationTests
{
    private const string Forget = "/usr/bin/sudo -k";
    private const string Cached = "sudo failed with exit code 1. sudo: broken The credentials of sudo can still be cached. Run sudo -k.";

    private static readonly ProcessOutput Broken = new(1, string.Empty, "sudo: broken");

    [LinuxFact]
    public async Task A_plan_without_elevation_reads_as_the_account_and_refuses_what_only_root_can_read()
    {
        // Arrange
        using ConvergeScenario host = new(Account, Ufw) { AllowElevation = false };

        // Act
        var report = await host.Plan();

        // Assert
        Outcomes(report).ShouldBe(["account: Changes", "ufw: Blocked"]);
        report.Run.Steps[1].Observed.Reason.ShouldBe("only root can read the state of ufw. Add --allow-elevation to allow sudo.");
        host.Commands.ShouldNotContain(static command => command.Contains("sudo", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task An_elevated_section_is_refused_without_allow_elevation()
    {
        // Arrange
        using ConvergeScenario host = new(Account, Dconf) { AllowElevation = false };

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["account: Blocked", "dconf: Applied"]);
        report.Run.Steps[0].Observed.Reason.ShouldBe("account changes the host as root. Add --allow-elevation to allow sudo.");
        host.Commands.ShouldNotContain(static command => command.Contains("sudo", StringComparison.Ordinal));
    }

    [LinuxTheory]
    [InlineData(false, "power: ElevationDenied")]
    [InlineData(true, "power: Applied")]
    public async Task A_section_of_windows_changes_only_in_an_elevated_process(bool isElevated, string outcome)
    {
        // Arrange
        using ConvergeScenario host = new(Power) { IsWindows = true, IsElevated = isElevated };

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe([outcome]);
        host.PowerStore.Changes.Contains("activate").ShouldBe(isElevated);
    }

    [LinuxTheory]
    [InlineData("success")]
    [InlineData("failure")]
    [InlineData("cancellation")]
    public async Task Sudo_forgets_its_credentials_on_success_failure_and_cancellation(string end)
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        using ConvergeScenario host = new(Ufw) { Fails = _ => end == "failure" };
        host.Changing = _ =>
        {
            if (end == "cancellation")
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }
        };

        // Act
        var exception = await Record.ExceptionAsync(async () => await host.Run(apply: true, cancellation.Token));

        // Assert
        var isCanceled = exception is OperationCanceledException;
        isCanceled.ShouldBe(end == "cancellation", exception?.ToString() ?? "The run ended without an exception.");
        host.Commands[^1].ShouldBe(Forget);
    }

    [LinuxFact]
    public async Task An_unexpected_exception_still_makes_sudo_forget_its_credentials()
    {
        // Arrange
        using ConvergeScenario host = new(Ufw);
        host.Running = static command =>
        {
            if (command == "/usr/sbin/ufw status")
            {
                throw new FormatException(command);
            }
        };

        // Act
        var exception = await Record.ExceptionAsync(host.Apply);

        // Assert
        exception.ShouldBeOfType<FormatException>();
        host.Commands[^1].ShouldBe(Forget);
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Credentials_that_stay_cached_are_reported(bool apply)
    {
        // Arrange
        using ConvergeScenario host = new(Ufw) { Forgotten = Broken };

        // Act
        var report = await host.Run(apply, TestContext.Current.CancellationToken);

        // Assert
        report.CredentialFailure.ShouldBe(Cached);
    }

    [LinuxFact]
    public async Task Credentials_that_stay_cached_after_a_cancellation_are_reported()
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        using ConvergeScenario host = new(Ufw) { Forgotten = Broken };
        host.Changing = _ =>
        {
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
        };

        // Act
        var exception = await Record.ExceptionAsync(async () => await host.Run(apply: true, cancellation.Token));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe(Cached);
    }

    [LinuxFact]
    public async Task Credentials_that_stay_cached_block_the_next_section_of_the_account()
    {
        // Arrange
        using ConvergeScenario host = new(Ufw, Dconf) { Forgotten = Broken };

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["ufw: Applied", "dconf: Blocked"]);
        report.Run.Steps[1].Observed.Reason.ShouldBe(Cached);
        host.Changes.ShouldBe(["ufw"]);
    }

    [LinuxFact]
    public async Task Sudo_has_no_credentials_while_a_program_of_the_account_runs()
    {
        // Arrange
        using ConvergeScenario host = new(Ufw, EngineClient);
        host.Write(".ssh/known_hosts", $"server.example.invalid ssh-ed25519 {SshKeys.Ed25519(1)}\n");

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["ufw: Applied", "engine-client: Satisfied"]);
        var sudoBeforePodman = host.Commands
            .TakeWhile(static command => !command.StartsWith("/example/podman", StringComparison.Ordinal))
            .Last(static command => command.StartsWith("/usr/bin/sudo", StringComparison.Ordinal));
        sudoBeforePodman.ShouldBe(Forget);
    }
}
