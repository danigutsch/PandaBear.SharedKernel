using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests the planned HTTP maintenance switch of the AppHost: the environment variable of a project and the dependency wait.</summary>
public sealed class HttpMaintenanceAppHostTests
{
    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public async Task A_project_receives_the_maintenance_switch_only_when_the_app_host_runs_in_maintenance(string setting, bool expected)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([$"--Maintenance:Enabled={setting}"]);
        var web = builder.AddContainer("web", "image");

        // Act
        web.WithHttpMaintenanceWhenConfigured();
        var variables = await EnvironmentVariables.Of(web.Resource);

        // Assert
        builder.RunsInHttpMaintenance().ShouldBe(expected);
        variables.ContainsKey("Maintenance__Enabled").ShouldBe(expected);
    }

    [Fact]
    public void Maintenance_is_off_without_the_switch_and_in_a_publish()
    {
        // Arrange
        var running = DistributedApplication.CreateBuilder([]);
        var publishing = DistributedApplication.CreateBuilder(["--operation", "publish", "--Maintenance:Enabled=true"]);

        // Act
        var runs = running.RunsInHttpMaintenance();
        var publishes = publishing.RunsInHttpMaintenance();

        // Assert
        runs.ShouldBeFalse();
        publishes.ShouldBeFalse();
    }

    [Fact]
    public void An_unparsable_switch_is_refused()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--Maintenance:Enabled=maybe"]);

        // Act
        Action read = () => _ = builder.RunsInHttpMaintenance();

        // Assert
        read.ShouldThrow<InvalidOperationException>().Message.ShouldContain("Maintenance:Enabled", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("true", WaitType.WaitUntilStarted)]
    [InlineData("false", WaitType.WaitUntilHealthy)]
    public void A_dependency_is_waited_for_until_healthy_or_only_until_started_in_maintenance(string setting, WaitType expected)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([$"--Maintenance:Enabled={setting}"]);
        var api = builder.AddContainer("api", "image");
        var web = builder.AddContainer("web", "image");

        // Act
        web.WaitForHttpDependency(api);

        // Assert
        var wait = web.Resource.Annotations.OfType<WaitAnnotation>().ShouldHaveSingleItem();
        wait.Resource.ShouldBeSameAs(api.Resource);
        wait.WaitType.ShouldBe(expected);
    }
}
