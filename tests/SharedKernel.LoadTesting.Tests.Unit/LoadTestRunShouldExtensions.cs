namespace SharedKernel.LoadTesting.Tests.Unit;

/// <summary>Assertions on what a load-test run did and did not start.</summary>
internal static class LoadTestRunShouldExtensions
{
    /// <summary>Asserts that the exception is an <see cref="InvalidOperationException"/> with exactly the message.</summary>
    /// <param name="exception">The exception that the run threw, if any.</param>
    /// <param name="message">The expected message.</param>
    public static void ShouldBeInvalidOperation(this Exception? exception, string message) =>
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe(message);

    /// <summary>Asserts that the run created no run directory, so nothing was recorded.</summary>
    /// <param name="repository">The repository that the run used.</param>
    public static void ShouldHaveNoRunDirectory(this LoadTestRepository repository) =>
        repository.RunDirectories().ShouldBe([]);

    /// <summary>Asserts that the generator was never started.</summary>
    /// <param name="generator">The generator that the run used.</param>
    public static void ShouldNotHaveRun(this RecordingLoadGenerator generator) =>
        generator.Received.ShouldBeNull();
}
