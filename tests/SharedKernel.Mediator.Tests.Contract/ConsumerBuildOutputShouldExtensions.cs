namespace SharedKernel.Mediator.Tests.Contract;

/// <summary>Named expectations on the text that a consumer project's build prints.</summary>
internal static class ConsumerBuildOutputShouldExtensions
{
    /// <summary>Asserts that the build printed its success line.</summary>
    /// <param name="buildOutput">What the build printed.</param>
    public static void ShouldHaveSucceeded(this string buildOutput) =>
        buildOutput.ShouldContain("Build succeeded.", StringComparison.Ordinal);
}
