using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.ConvergeScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests where <see cref="WorkstationConverge"/> runs the steps of its caller that install programs, and what they hold back.</summary>
[Trait(TestTraitNames.CapabilityName, "Converge")]
[SupportedOSPlatform("linux")]
public sealed class ConvergePackageTests
{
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
        before.ShouldBe([null, "/usr/bin/sudo -k"], "ufw used sudo before the check after the apply observed the step again.");
    }
}
