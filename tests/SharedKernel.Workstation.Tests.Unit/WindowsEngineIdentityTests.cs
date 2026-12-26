namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests the files of a client identity with the access control lists of a real Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class WindowsEngineIdentityTests
{
    [WindowsFact]
    public async Task An_identity_is_installed_and_renewed_below_the_local_application_data()
    {
        // Arrange
        using HomeScenario home = new();
        var renewed = EngineCertificates.Identity(EngineRole.Client);
        _ = await StepRun.Apply(new EngineIdentityStep(EngineCertificates.Identity(EngineRole.Client), home.Home));

        // Act
        var report = await StepRun.Apply(new EngineIdentityStep(renewed, home.Home));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        home.Installed(Path.Join("SharedKernel.Workstation", "engine", "key.pem")).ShouldBe(renewed.Files["key.pem"]);
    }

    [WindowsFact]
    public async Task A_directory_that_takes_the_rules_of_its_parent_blocks_the_step()
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf(Path.Join("SharedKernel.Workstation", "engine")));

        // Act
        var observation = await StepRun.Plan(new EngineIdentityStep(EngineCertificates.Identity(EngineRole.Client), home.Home));

        // Assert
        observation.Reason.ShouldContain("must give no other account access", StringComparison.Ordinal);
    }
}
