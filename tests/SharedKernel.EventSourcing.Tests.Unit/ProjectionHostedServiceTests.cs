using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Tests that the polling host runs the registered projections in a fresh scope.</summary>
public sealed class ProjectionHostedServiceTests
{
    [Fact]
    public async Task The_host_projects_new_events_until_it_stops()
    {
        // Arrange
        using var scenario = ProjectionScenario.Empty();
        scenario.Store.Add(1, new NameChanged("a"));
        var projection = scenario.AddProjection("tours");
        var services = new ServiceCollection();
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<ProjectionHostedService>>(Microsoft.Extensions.Logging.Abstractions.NullLogger<ProjectionHostedService>.Instance);
        services.AddMetrics();
        services.AddSingleton<IEventStore>(scenario.Store);
        services.AddSingleton<IProjectionCheckpointStore>(scenario.Checkpoints);
        services.AddSingleton<IProjection>(projection);
        services.AddProjectionRunner(new ProjectionRunnerOptions(scenario.Capture.Telemetry, "test-projections")
        {
            PollInterval = TimeSpan.FromMilliseconds(10),
        });
        await using var provider = services.BuildServiceProvider();
        var host = provider.GetServices<IHostedService>().OfType<ProjectionHostedService>().ShouldHaveSingleItem();
        var ct = TestContext.Current.CancellationToken;

        // Act
        await host.StartAsync(ct);
        await EventSourcingTestFactory.WaitFor(() => scenario.Checkpoints.PositionOf("tours") == 1, ct);
        scenario.Store.Add(2, new NameChanged("b"));
        await EventSourcingTestFactory.WaitFor(() => scenario.Checkpoints.PositionOf("tours") == 2, ct);
        await host.StopAsync(ct);

        // Assert
        projection.Applied.ShouldBe([1, 2]);
    }

    [Fact]
    public async Task AddProjectionRunner_registers_a_scoped_runner_and_one_host()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var services = new ServiceCollection();
        services.AddMetrics();
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<ProjectionHostedService>>(Microsoft.Extensions.Logging.Abstractions.NullLogger<ProjectionHostedService>.Instance);
        services.AddSingleton<IEventStore>(new ListEventStore());
        services.AddSingleton<IProjectionCheckpointStore>(new MemoryCheckpointStore());
        var options = new ProjectionRunnerOptions(capture.Telemetry, "test-projections");

        // Act
        services.AddProjectionRunner(options);
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        // Assert
        scope.ServiceProvider.GetRequiredService<ProjectionRunner>().ShouldNotBeNull();
        provider.GetRequiredService<ProjectionRunnerOptions>().ShouldBeSameAs(options);
        provider.GetServices<IHostedService>().OfType<ProjectionHostedService>().ShouldHaveSingleItem();
    }

    [Fact]
    public void AddProjectionRunner_rejects_missing_arguments_and_invalid_options()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var services = new ServiceCollection();
        var options = new ProjectionRunnerOptions(capture.Telemetry, "test-projections");
        Func<object?> withoutServices = () => ProjectionServiceCollectionExtensions.AddProjectionRunner(null!, options);
        Func<object?> withoutOptions = () => services.AddProjectionRunner(null!);
        Func<object?> invalid = () => services.AddProjectionRunner(options with { BatchSize = -1 });

        // Act, Assert
        withoutServices.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
        withoutOptions.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("options");
        invalid.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("BatchSize");
    }

    [Fact]
    public void The_host_rejects_missing_arguments()
    {
        // Arrange
        using var capture = new ProjectionTelemetryCapture();
        var provider = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        var meters = provider.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<ProjectionHostedService>.Instance;
        var options = new ProjectionRunnerOptions(capture.Telemetry, "test-projections");
        Func<object?> withoutScopes = () => new ProjectionHostedService(null!, meters, logger, options);
        Func<object?> withoutOptions = () => new ProjectionHostedService(scopes, meters, logger, null!);
        Func<object?> invalid = () => new ProjectionHostedService(scopes, meters, logger, options with { BatchSize = 0 });

        // Act, Assert
        withoutScopes.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("scopeFactory");
        withoutOptions.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("options");
        invalid.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("BatchSize");
    }
}
