namespace SharedKernel.Testing.CodeFixRunner.Tests.Component;

/// <summary>Tests the child processes that the code fix runner tests start: their environment, their time limit and how its expiry is reported.</summary>
public sealed class CodeFixRunnerProcessTests : IDisposable
{
    private readonly TemporaryDirectory projectDirectory = new();

    [Fact]
    public void Runner_child_starts_no_build_server()
    {
        // Act
        var startInfo = CodeFixRunnerProcess.RunnerStartInfo(projectDirectory.Path, ["Sample.Tests.csproj"]);

        // Assert
        BuildServerVariables.Of(startInfo).ShouldBe(BuildServerVariables.OptOut);
        Path.IsPathFullyQualified(startInfo.FileName).ShouldBeTrue(startInfo.FileName);
    }

    [Fact]
    public void Compile_item_query_starts_no_build_server()
    {
        // Act
        var startInfo = CodeFixRunnerProcess.CompileItemsStartInfo(Path.Combine(projectDirectory.Path, "Sample.Tests.csproj"), "Debug");

        // Assert
        BuildServerVariables.Of(startInfo).ShouldBe(BuildServerVariables.OptOut);
        startInfo.ArgumentList.ShouldContain("-nodeReuse:false");
        Path.IsPathFullyQualified(startInfo.FileName).ShouldBeTrue(startInfo.FileName);
    }

    [Fact]
    public async Task Child_that_outlives_the_time_limit_is_reported_as_a_timeout_that_names_its_command()
    {
        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<TimeoutException>(async () => await CodeFixRunnerProcess.Run(
            projectDirectory.Path,
            ["Sample.Tests.csproj"],
            TimeSpan.FromMilliseconds(1),
            TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldContain("SharedKernel.Testing.CodeFixRunner.dll", StringComparison.Ordinal);
        exception.Message.ShouldContain("Sample.Tests.csproj", StringComparison.Ordinal);
        exception.Message.ShouldContain(projectDirectory.Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Canceled_caller_is_not_reported_as_a_timeout()
    {
        // Arrange
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        // Act, Assert
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>(async () => await CodeFixRunnerProcess.Run(projectDirectory.Path, ["Sample.Tests.csproj"], canceled.Token));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        projectDirectory.Dispose();
    }
}
