using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the complete host command with independently observable guest responses.</summary>
public sealed class HostCommandTests
{
    private static readonly ProcessOutput Owner = new(0, "owner\n");
    private static readonly ProcessOutput Installed = new(0, "docker.io\t29.1\tii \ndocker-compose-v2\t2.40\tii \n");

    [Theory]
    [InlineData("plan", 0)]
    [InlineData("verify", 1)]
    public async Task Missing_packages_produce_a_read_only_plan(string verb, int expected)
    {
        // Arrange
        using var site = new HostCommandFixture();
        var controller = ScriptedProcessRunner.InOrder(Owner, new ProcessOutput(0, ""));

        // Act
        var result = await site.Invoke(controller, verb);

        // Assert
        result.ExitCode.ShouldBe(expected);
        result.Output.ShouldContain("package Install docker.io", StringComparison.Ordinal);
        result.Output.ShouldContain("package Install docker-compose-v2", StringComparison.Ordinal);
        controller.Runs.Count.ShouldBe(2);
        controller.Runs.ShouldNotContain(run => run.Arguments[^1].Contains("sudo", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("apply")]
    [InlineData("verify")]
    public async Task Reports_versions_only_after_observing_the_daemon_and_plugin(string verb)
    {
        // Arrange
        using var site = new HostCommandFixture();
        ProcessOutput[] inventory = verb == "apply" ? [Installed, Installed] : [Installed];
        var controller = ScriptedProcessRunner.InOrder([Owner, .. inventory, new ProcessOutput(0, "29.1\n"), new ProcessOutput(0, "2.40\n")]);

        // Act
        var result = await site.Invoke(controller, verb);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.Trim().ShouldBe("Docker 29.1 and Compose 2.40");
        var calls = controller.Runs.Select(run => run.Arguments[^1]).ToArray();
        calls[^2].ShouldContain("'/usr/bin/sudo' '-n' '--' '/usr/bin/docker' 'version'", StringComparison.Ordinal);
        calls[^1].ShouldContain("'/usr/bin/docker' 'compose' 'version'", StringComparison.Ordinal);
        calls[^1].ShouldNotContain("sudo", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "other")]
    [InlineData(255, "")]
    public async Task Refuses_a_different_account_or_a_failed_login_before_apt(int code, string account)
    {
        // Arrange
        using var site = new HostCommandFixture();
        var controller = ScriptedProcessRunner.InOrder(new ProcessOutput(code, account));

        // Act
        var result = await site.Invoke(controller, "apply");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("login verification", StringComparison.Ordinal);
        controller.Runs.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(1, "29", 0, "2")]
    [InlineData(0, "29", 1, "2")]
    [InlineData(0, " ", 0, "2")]
    [InlineData(0, "29", 0, " ")]
    public async Task Verify_requires_both_observed_versions(int engineCode, string engine, int pluginCode, string plugin)
    {
        // Arrange
        using var site = new HostCommandFixture();
        var controller = ScriptedProcessRunner.InOrder(Owner, Installed, new ProcessOutput(engineCode, engine), new ProcessOutput(pluginCode, plugin));

        // Act
        var result = await site.Invoke(controller, "verify");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("native version queries", StringComparison.Ordinal);
        result.Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_package_observation_stops_before_runtime_queries()
    {
        // Arrange
        using var site = new HostCommandFixture();
        var controller = ScriptedProcessRunner.InOrder(Owner, new ProcessOutput(1, ""));

        // Act
        var result = await site.Invoke(controller, "verify");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("dpkg-query", StringComparison.Ordinal);
        controller.Runs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_partial_archive_lock_cannot_reach_an_install_command()
    {
        // Arrange
        using var site = new HostCommandFixture();
        var controller = ScriptedProcessRunner.InOrder(Owner);

        // Act
        var result = await site.Invoke(controller, "apply", "--apt-lock", "missing.json");

        // Assert
        result.ExitCode.ShouldBe(2);
        controller.Runs.ShouldHaveSingleItem();
    }
}
