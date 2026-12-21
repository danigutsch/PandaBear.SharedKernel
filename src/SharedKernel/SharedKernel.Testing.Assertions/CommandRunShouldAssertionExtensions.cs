using static SharedKernel.Testing.Assertions.UserMessageAssertions;

namespace SharedKernel.Testing.Assertions;

/// <summary>Provides assertions for the outcome of a command invocation.</summary>
public static class CommandRunShouldAssertionExtensions
{
    /// <summary>Verifies that the command exited with code 0 and returns the run for further assertions.</summary>
    /// <param name="actual">The recorded command outcome.</param>
    /// <returns>The same run, so the test can assert on its output.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="actual"/> is <see langword="null"/>.</exception>
    public static CommandRun ShouldSucceed(this CommandRun actual)
    {
        ArgumentNullException.ThrowIfNull(actual);
        Xunit.Assert.True(actual.ExitCode == 0, $"Expected exit code 0 but received {actual.ExitCode}.{Describe(actual)}");
        return actual;
    }

    /// <summary>Verifies that the command exited with code 0 and returns the run for further assertions.</summary>
    /// <param name="actual">The recorded command outcome.</param>
    /// <param name="userMessage">Why the test expects the assertion to hold; the failure message starts with it.</param>
    /// <returns>The same run, so the test can assert on its output.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="actual"/> or <paramref name="userMessage"/> is <see langword="null"/>.</exception>
    public static CommandRun ShouldSucceed(this CommandRun actual, string userMessage) =>
        WithUserMessage(userMessage, () => actual.ShouldSucceed());

    /// <summary>Verifies that the command exited with code 0 and wrote nothing to standard error.</summary>
    /// <param name="actual">The recorded command outcome.</param>
    /// <returns>The same run, so the test can assert on its output.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="actual"/> is <see langword="null"/>.</exception>
    public static CommandRun ShouldSucceedQuietly(this CommandRun actual)
    {
        actual.ShouldSucceed();
        Xunit.Assert.True(actual.Error.Length == 0, $"Expected empty standard error.{Describe(actual)}");
        return actual;
    }

    /// <summary>Verifies that the command exited with code 0 and wrote nothing to standard error.</summary>
    /// <param name="actual">The recorded command outcome.</param>
    /// <param name="userMessage">Why the test expects the assertion to hold; the failure message starts with it.</param>
    /// <returns>The same run, so the test can assert on its output.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="actual"/> or <paramref name="userMessage"/> is <see langword="null"/>.</exception>
    public static CommandRun ShouldSucceedQuietly(this CommandRun actual, string userMessage) =>
        WithUserMessage(userMessage, () => actual.ShouldSucceedQuietly());

    /// <summary>Verifies that the command exited with the expected failure code and explained itself on standard error.</summary>
    /// <param name="actual">The recorded command outcome.</param>
    /// <param name="expectedExitCode">The exit code the command must return; it must not be 0.</param>
    /// <param name="expectedError">Text that standard error must contain, compared ordinally.</param>
    /// <returns>The same run, so the test can assert on further output.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="actual"/> or <paramref name="expectedError"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="expectedExitCode"/> is 0.</exception>
    public static CommandRun ShouldFail(this CommandRun actual, int expectedExitCode, string expectedError)
    {
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(expectedError);
        ArgumentOutOfRangeException.ThrowIfZero(expectedExitCode);
        Xunit.Assert.True(actual.ExitCode == expectedExitCode, $"Expected exit code {expectedExitCode} but received {actual.ExitCode}.{Describe(actual)}");
        Xunit.Assert.True(
            actual.Error.Contains(expectedError, StringComparison.Ordinal),
            $"Expected standard error to contain \"{expectedError}\".{Describe(actual)}");
        return actual;
    }

    /// <summary>Verifies that the command exited with the expected failure code and explained itself on standard error.</summary>
    /// <param name="actual">The recorded command outcome.</param>
    /// <param name="expectedExitCode">The exit code the command must return; it must not be 0.</param>
    /// <param name="expectedError">Text that standard error must contain, compared ordinally.</param>
    /// <param name="userMessage">Why the test expects the assertion to hold; the failure message starts with it.</param>
    /// <returns>The same run, so the test can assert on further output.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="actual"/>, <paramref name="expectedError"/> or <paramref name="userMessage"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="expectedExitCode"/> is 0.</exception>
    public static CommandRun ShouldFail(this CommandRun actual, int expectedExitCode, string expectedError, string userMessage) =>
        WithUserMessage(userMessage, () => actual.ShouldFail(expectedExitCode, expectedError));

    private static string Describe(CommandRun run) =>
        $"{Environment.NewLine}Standard output: \"{run.Output}\"{Environment.NewLine}Standard error: \"{run.Error}\"";
}
