namespace SharedKernel.CI.Tool.Tests;

/// <summary>Assertions on the child processes that a <see cref="ProcessLog"/> recorded.</summary>
internal static class ProcessLogShouldExtensions
{
    /// <summary>Verifies that every process started was Git, so nothing was restored, built, or tested.</summary>
    public static void ShouldOnlyHaveStartedGit(this ProcessLog processes) =>
        processes.Calls.ShouldAllSatisfy(call => call.FileName.ShouldBe("git"));

    /// <summary>Verifies that no dotnet command was started.</summary>
    public static void ShouldNotHaveStartedDotnet(this ProcessLog processes) =>
        processes.Commands.ShouldNotContain(static command => command.StartsWith("dotnet", StringComparison.Ordinal));

    /// <summary>Verifies that <c>dotnet test</c> was not started.</summary>
    public static void ShouldNotHaveStartedDotnetTest(this ProcessLog processes) =>
        processes.Commands.ShouldNotContain(static command => command.StartsWith("dotnet test", StringComparison.Ordinal));

    /// <summary>Verifies that <c>local-check</c> ran no test project.</summary>
    public static void ShouldNotHaveRunTestProjects(this ProcessLog processes) =>
        processes.Commands.ShouldNotContain(static command => command.Contains("--progress", StringComparison.Ordinal));
}
