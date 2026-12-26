namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which SSH configuration could send Podman to another server than the declared and pinned one.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class PodmanSshConfigurationTests
{
    [Theory]
    [InlineData("Host server.example.invalid\n  HostName other.example.invalid\n")]
    [InlineData("HostName other.example.invalid\n")]
    [InlineData("Host work *.example.invalid\n  hostname=other.example.invalid\n")]
    [InlineData("Host SERVER.example.invalid\r\n\tHOSTNAME = other.example.invalid\r\n")]
    [InlineData("Host server.example.invalid?\n  HostName other.example.invalid\n")]
    [InlineData("Host \"server.example.invalid\"\n  HostName other.example.invalid\n")]
    [InlineData("Host work\n  HostName work.example.invalid\nMatch all\n  HostName other.example.invalid\n")]
    [InlineData("Host *\n  HostName %h\n")]
    [InlineData("Host * !other.example.invalid\n  HostName other.example.invalid\n")]
    public async Task Another_host_name_for_the_declared_host_blocks_the_step_before_podman_starts(string text)
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(text);

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldStartWith(
            $"{account.Home.PathOf(EngineClientScenario.Configuration)} sets a HostName that can count for server.example.invalid", StringComparison.Ordinal);
        account.Runner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("Host work\n  HostName other.example.invalid\n")]
    [InlineData("Host serverXexample.invalid\n  HostName other.example.invalid\n")]
    [InlineData("Host *\n  User other\n  Port 22\n  IdentityFile ~/.ssh/other\n  # HostName other.example.invalid\n")]
    [InlineData("Host server.example.invalid\n  HostName server.example.invalid # the same\n")]
    [InlineData("Host * !server.example.invalid\n  HostName other.example.invalid\n")]
    [InlineData("Host work\n  Include \"other\"\n")]
    [InlineData("Include missing missing.d/*.conf\n")]
    public async Task A_configuration_that_keeps_the_declared_host_does_not_matter(string text)
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(text);

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
    }

    [Theory]
    [InlineData("Include fragment\n", ".ssh/fragment")]
    [InlineData("Host *\n  Include work.d/*.conf\n", ".ssh/work.d/1.conf")]
    [InlineData("Include ~/tools/ssh\n", "tools/ssh")]
    public async Task An_included_file_counts_as_part_of_the_configuration(string text, string included)
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(text);
        _ = account.Home.WithInstalled(included, "HostName other.example.invalid\n");

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(" sets a HostName that can count for server.example.invalid", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Include \"fragment\"\n")]
    [InlineData("Include %d/fragment\n")]
    [InlineData("Include ${EXAMPLE}/fragment\n")]
    [InlineData("Include ~other/fragment\n")]
    [InlineData("Include *.d/fragment\n")]
    [InlineData("Include [ab]\n")]
    public async Task An_include_that_cannot_be_followed_blocks_the_step(string text)
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(text);

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(" has an Include that cannot be followed", StringComparison.Ordinal);
        account.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_that_includes_itself_blocks_the_step()
    {
        // Arrange
        using var account = new EngineClientScenario().Configures("Include config\n");

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldStartWith("The SSH configuration includes too many files", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_too_large_blocks_the_step()
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(new string('#', (1024 * 1024) + 1));

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldEndWith("is larger than 1 MiB.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host *\n  HostName other.example.invalid\n")]
    [InlineData("Include system.d/*.conf\n")]
    public async Task The_configuration_of_the_system_counts_too(string text)
    {
        // Arrange
        using EngineClientScenario account = new();
        _ = account.Home
            .WithInstalled("system/etc/ssh/ssh_config", text)
            .WithInstalled("system/etc/ssh/system.d/1.conf", "HostName other.example.invalid\n");

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(" sets a HostName that can count for server.example.invalid", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_name_that_appears_after_the_plan_keeps_the_connection()
    {
        // Arrange
        using var account = new EngineClientScenario().With(uri: "ssh://example@old.example.invalid:22/run/user/1234/podman/podman.sock");
        account.AfterFirstList = () => account.Configures("HostName other.example.invalid\n");

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Failure().ShouldContain(" sets a HostName that can count for server.example.invalid", StringComparison.Ordinal);
        account.Changes.ShouldBeEmpty();
    }
}
