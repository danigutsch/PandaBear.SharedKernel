using SharedKernel.InfrastructureInventory;

namespace SharedKernel.ServiceRecovery.Tests;

/// <summary>Checks explicit project, custody and independent source requirements before any native operation.</summary>
public sealed class RecoveryCommandTests
{
    [Fact]
    public void Restore_requires_both_site_deployments_and_an_independent_identity()
    {
        var parsed = RecoveryCommand.Create().Parse(["restore", "--site", "target.yaml", "--service", "git", "--project", "target"]);

        parsed.Errors.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("backup")]
    [InlineData("fence")]
    [InlineData("verify")]
    [InlineData("restore")]
    public void Provides_documented_native_recovery_modes(string mode)
    {
        var command = RecoveryCommand.Create().Subcommands.ShouldHaveSingleItem(command => command.Name == mode);

        command.Options.Select(option => option.Name).ShouldContain("--project");
        command.Options.Select(option => option.Name).ShouldContain("--archive");
    }

    [Fact]
    public void Refuses_a_project_that_differs_from_the_host_management_declaration()
    {
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path);

        Action select = () => scenario.Instance("different-project");

        select.ShouldThrow<ArgumentException>();
        scenario.Requests.ShouldBeEmpty();
    }

    [Fact]
    public void Rejects_an_undeclared_service_before_contacting_the_runtime()
    {
        using var root = new TemporaryDirectory();
        var compose = Path.Join(root.Path, "compose.yaml");
        File.WriteAllText(compose, "services: {}\n");
        var site = new Inventory([], [], []);

        Action select = () => RecoveryDeployment.Select(site, "not-placed", "git", "project", compose);

        select.ShouldThrow<ArgumentException>();
    }
}
