namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what <see cref="EngineLocalStep"/> accepts of an engine that another account offers.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class EngineLocalStepTests
{
    [Theory]
    [InlineData(true, "socket|engine|engine-users|660")]
    [InlineData(false, "Socket|engine|engine-users|660")]
    public async Task An_engine_as_declared_needs_nothing(bool isLinux, string status)
    {
        // Arrange
        EngineLocalScenario host = new() { IsLinux = isLinux, Status = status };

        // Act, Assert
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [Theory]
    [InlineData("symbolic link|engine|engine-users|777", "/var/run/example.sock is not a socket.")]
    [InlineData("socket|other|engine-users|660", "/var/run/example.sock has the owner other, the group engine-users, and the mode 660, but engine, engine-users, and 660 are declared.")]
    [InlineData("socket|engine|other|660", "/var/run/example.sock has the owner engine, the group other, and the mode 660, but engine, engine-users, and 660 are declared.")]
    [InlineData("socket|engine|engine-users|666", "/var/run/example.sock has the owner engine, the group engine-users, and the mode 666, but engine, engine-users, and 660 are declared.")]
    public async Task A_socket_that_differs_blocks_the_step_before_the_engine_is_asked(string status, string reason)
    {
        // Arrange
        EngineLocalScenario host = new() { Status = status };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe(reason);
        host.Runner.Runs.ShouldHaveSingleItem().FileName.ShouldBe("/usr/bin/stat");
    }

    [Fact]
    public async Task An_engine_that_does_not_answer_blocks_the_step()
    {
        // Arrange
        EngineLocalScenario host = new() { Answers = false };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("Asking the engine for its version failed with exit code 1. Cannot connect to the engine.");
    }

    [Theory]
    [InlineData("null", "The Docker CLI has no working Compose plugin. " + EngineLocalScenario.Plugin + " is declared.")]
    [InlineData("""[{"Name":"compose","Path":"/broken","Err":"exec format error"}]""", "The Docker CLI has no working Compose plugin. " + EngineLocalScenario.Plugin + " is declared.")]
    [InlineData("no JSON", "The Docker CLI printed a list of plugins that is not understood.")]
    public async Task A_list_without_a_usable_compose_plugin_blocks_the_step(string plugins, string reason)
    {
        // Arrange
        EngineLocalScenario host = new() { Plugins = plugins };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe(reason);
    }

    [Fact]
    public async Task Another_compose_plugin_blocks_the_step()
    {
        // Arrange
        EngineLocalScenario host = new() { Plugins = EngineLocalScenario.Compose("/usr/lib/docker/cli-plugins/docker-compose", "v2.39.4") };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe($"The Docker CLI uses the Compose plugin /usr/lib/docker/cli-plugins/docker-compose, but {EngineLocalScenario.Plugin} is declared.");
    }

    [Theory]
    [InlineData("v2.18.0", null)]
    [InlineData("2.18.1-desktop.1", null)]
    [InlineData("5.0.0", null)]
    [InlineData("v2.17.9", "Compose has the version v2.17.9, but 2.18 or later is declared.")]
    [InlineData("dev", "Compose has the version dev, but 2.18 or later is declared.")]
    public async Task Compose_must_have_at_least_the_declared_version(string version, string? reason)
    {
        // Arrange
        EngineLocalScenario host = new() { Plugins = EngineLocalScenario.Compose(EngineLocalScenario.Plugin, version) };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe(reason);
    }

    [Fact]
    public async Task A_home_directory_that_ends_with_a_separator_is_the_same_directory()
    {
        // Arrange
        EngineLocalScenario host = new() { HomeSuffix = "/" };

        // Act, Assert
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [Fact]
    public async Task The_home_directory_of_another_account_is_refused_before_anything_runs()
    {
        // Arrange
        EngineLocalScenario host = new() { OwnsHome = false };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("/home/example does not belong to the account that runs this.");
        host.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Root_is_refused_before_anything_runs()
    {
        // Arrange
        EngineLocalScenario host = new() { IsElevated = true };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("The engine is for an ordinary account. Run this without administrator rights.");
        host.Runner.Runs.ShouldBeEmpty();
    }
}
