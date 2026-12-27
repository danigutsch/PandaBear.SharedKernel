using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.ConvergeScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests where <see cref="WorkstationConverge"/> runs the steps of its caller that install programs, and what they hold back.</summary>
[Trait(TestTraitNames.CapabilityName, "Converge")]
[SupportedOSPlatform("linux")]
public sealed class ConvergePackageTests
{
    private const string Forget = "/usr/bin/sudo -k";

    [LinuxFact]
    public async Task Package_steps_run_after_the_files_and_before_the_sections_that_use_their_programs()
    {
        // Arrange
        using var host = new ConvergeScenario(HomeFiles, Wsl, Account, Dconf).OnWsl();
        host.Write("etc/wsl.conf", "[boot]\nsystemd=true\n");
        host.PackageSteps.AddRange([new FakePackageStep("externals", null, "one"), new FakePackageStep("packages", ["externals"], "two")]);

        // Act
        var report = await host.Plan();

        // Assert
        report.Run.Steps.Select(static step => step.Name).ShouldBe(["home-files", "wsl-conf", "externals", "packages", "account", "dconf"]);
    }

    [LinuxFact]
    public async Task A_failed_externals_step_blocks_packages_and_keeps_earlier_files()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Account, Dconf, UserUnits, EngineClient);
        host.Write(".ssh/known_hosts", $"server.example.invalid ssh-ed25519 {SshKeys.Ed25519(1)}\n");
        FakePackageStep externals = new("externals", null, "broken tool", "other tool");
        FakePackageStep packages = new("packages", ["externals"], "package");
        host.PackageSteps.AddRange([externals, packages]);

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(
            ["home-files: Applied", "externals: Applied", "packages: Blocked", "account: Blocked", "dconf: Blocked", "units: Blocked", "engine-client: Satisfied"]);
        host.HomeFile.ShouldExistAsFile();
        externals.Done.ShouldBe(["other tool"], "The changes of the step are independent.");
        packages.Done.ShouldBeEmpty();
        host.Changes.ShouldBeEmpty();
        report.Run.Steps[2].Observed.Reason.ShouldBe("Requires 'externals', which did not end satisfied.");
        report.Run.Steps[3].Observed.Reason.ShouldBe("Requires 'packages', which did not end satisfied.");
    }

    [LinuxFact]
    public async Task Packages_without_externals_need_nothing()
    {
        // Arrange
        using ConvergeScenario host = new(Dconf);
        FakePackageStep packages = new("packages", ["externals"], "package");
        host.PackageSteps.Add(packages);

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["packages: Applied", "dconf: Applied"]);
        report.Verification.ShouldNotBeNull().IsComplete.ShouldBeTrue();
        packages.Done.ShouldBe(["package"]);
    }

    [LinuxFact]
    public async Task Credentials_are_forgotten_before_a_package_step()
    {
        // Arrange
        using ConvergeScenario host = new(Ufw);
        List<string?> before = [];
        FakePackageStep packages = new("packages", null) { Observing = () => before.Add(host.Commands.LastOrDefault()) };
        host.PackageSteps.Add(packages);

        // Act
        var report = await host.Apply();

        // Assert
        report.Verification.ShouldNotBeNull().IsComplete.ShouldBeTrue();
        before.ShouldBe([Forget, Forget], "The credentials can be from before the run, and ufw used sudo before the check after the apply.");
    }

    [LinuxFact]
    public async Task Credentials_that_a_program_of_the_packages_cached_itself_are_forgotten_before_the_next_step_and_at_the_end()
    {
        // Arrange
        using ConvergeScenario host = new(EngineClient);
        host.Write(".ssh/known_hosts", $"server.example.invalid ssh-ed25519 {SshKeys.Ed25519(1)}\n");
        List<string?> before = [];
        host.PackageSteps.AddRange(
        [
            new FakePackageStep("packages", null, "package"),
            new FakePackageStep("externals-decoded", ["packages"], "tool") { Observing = () => before.Add(host.Commands.LastOrDefault()) },
        ]);

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["packages: Applied", "externals-decoded: Applied", "engine-client: Satisfied"]);
        before.ShouldAllSatisfy(static command => command.ShouldBe(Forget));
        var beforePodman = host.Commands.TakeWhile(static command => !command.StartsWith("/example/podman", StringComparison.Ordinal));
        beforePodman.Last(static command => !command.StartsWith("/usr/bin/test", StringComparison.Ordinal)).ShouldBe(Forget);
        host.Commands[^1].ShouldBe(Forget);
    }

    [LinuxFact]
    public async Task A_failed_last_package_step_blocks_the_sections_that_use_its_programs()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Account, Dconf, UserUnits);
        host.PackageSteps.AddRange([new FakePackageStep("packages", null), new FakePackageStep("externals-decoded", ["packages"], "broken tool")]);

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(
            ["home-files: Applied", "packages: Satisfied", "externals-decoded: Failed", "account: Blocked", "dconf: Blocked", "units: Blocked"]);
        report.Run.Steps[3].Observed.Reason.ShouldBe("Requires 'externals-decoded', which did not end satisfied.");
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_unexpected_exception_of_a_package_step_still_makes_sudo_forget_its_credentials(bool keepsCredentials)
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles);
        host.PackageSteps.Add(new FakePackageStep("packages", null)
        {
            Observing = () =>
            {
                host.Forgotten = keepsCredentials ? new ProcessOutput(1, string.Empty, "sudo: broken") : host.Forgotten;
                throw new FormatException("unexpected");
            },
        });

        // Act
        var exception = await Record.ExceptionAsync(host.Apply);

        // Assert
        host.Commands.Count(static command => command == Forget).ShouldBe(2, "One before the step and one at the end.");
        exception.ShouldNotBeNull().Message.ShouldBe(
            keepsCredentials ? "sudo failed with exit code 1. sudo: broken The credentials of sudo can still be cached. Run sudo -k." : "unexpected");
        var cause = exception.InnerException ?? exception;
        cause.ShouldBeOfType<FormatException>();
    }

    [LinuxFact]
    public async Task A_status_of_sudo_that_cannot_be_read_does_not_count_as_no_sudo()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles) { Forgotten = new ProcessOutput(1, string.Empty, "sudo: broken") };
        host.Write("usr/bin/sudo", string.Empty);
        File.SetUnixFileMode(Path.Join(host.Root, "usr/bin/sudo"), UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.SetUser);
        host.Running = static command =>
        {
            if (command.StartsWith("/usr/bin/stat", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("stat does not start");
            }
        };
        host.PackageSteps.Add(new FakePackageStep("packages", null));

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["home-files: Applied", "packages: Blocked"]);
        report.CredentialFailure.ShouldNotBeNull();
    }
}
