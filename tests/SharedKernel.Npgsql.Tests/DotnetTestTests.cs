using SharedKernel.TestServices.Host;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests the test runner command and the environment inherited by the suite.</summary>
public sealed class DotnetTestTests
{
    [Fact]
    public void Arguments_and_relative_paths_are_forwarded_from_the_callers_working_directory()
    {
        // Arrange
        string[] arguments = ["--solution", "../other directory/Suite.slnx", "-c", "Release", "--no-build", "--no-restore", "-p:RepositoryTargetFramework=net99.0"];

        // Act
        var command = DotnetTest.CreateStartInfo(arguments, []);

        // Assert
        command.ArgumentList.ToArray().ShouldBe(arguments.Prepend("test").ToArray());
        command.WorkingDirectory.ShouldBeEmpty();
        command.UseShellExecute.ShouldBeFalse();
        command.RedirectStandardOutput.ShouldBeFalse();
        command.RedirectStandardError.ShouldBeFalse();
    }

    [Fact]
    public void Each_child_receives_its_own_service_environment()
    {
        // Arrange
        var variables = SharedTestServices.Variables;
        var parentValue = Environment.GetEnvironmentVariable(variables[0]);

        // Act
        var first = DotnetTest.CreateStartInfo([], [(variables[0], "first postgres"), (variables[1], "first redis"), (variables[2], "first website")]);
        var second = DotnetTest.CreateStartInfo([], [(variables[0], "second postgres")]);

        // Assert
        first.Environment[variables[0]].ShouldBe("first postgres");
        first.Environment[variables[1]].ShouldBe("first redis");
        first.Environment[variables[2]].ShouldBe("first website");
        second.Environment[variables[0]].ShouldBe("second postgres");
        first.ArgumentList.ShouldHaveSingleItem().ShouldBe("test");
        first.Environment.ContainsKey("GH_TOKEN").ShouldBeFalse();
        first.Environment.ContainsKey("GITHUB_TOKEN").ShouldBeFalse();
        string.Equals(parentValue, Environment.GetEnvironmentVariable(variables[0]), StringComparison.Ordinal).ShouldBeTrue();
    }

    [Fact]
    public async Task An_already_cancelled_run_returns_the_callers_cancellation()
    {
        // Arrange
        var token = new CancellationToken(canceled: true);

        // Act
        Func<Task> run = () => DotnetTest.Run([], [], token);
        var failure = await run.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        failure.CancellationToken.ShouldBe(token);
    }
}
