namespace SharedKernel.Secrets.Age.Tests.Unit;

/// <summary>Assertions on the requests a <see cref="FakeToolRunner"/> recorded.</summary>
internal static class FakeToolRunnerShouldExtensions
{
    /// <summary>Asserts that exactly one program ran, with the given executable and arguments and an empty environment.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="executable">The expected program path.</param>
    /// <param name="arguments">The expected arguments, in order.</param>
    /// <returns>The request, for further checks on its input.</returns>
    public static ToolRequest ShouldHaveRunOnce(this FakeToolRunner runner, string executable, params string[] arguments)
    {
        var request = runner.Requests.ShouldHaveSingleItem();
        request.Executable.ShouldBe(executable);
        request.Arguments.ShouldBe(arguments);
        request.Environment.ShouldBeEmpty();
        return request;
    }
}
