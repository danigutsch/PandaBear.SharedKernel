namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Applies the shared command assertions to a screened run, which keeps the same exit code and streams.</summary>
internal static class ScreenedRunShouldExtensions
{
    /// <summary>Verifies the exit code and the output together.</summary>
    /// <param name="run">The screened run.</param>
    /// <param name="expected">The exit code and the output that the command must produce.</param>
    public static void ShouldBe(this ScreenedRun run, (int ExitCode, string Output) expected)
    {
        ArgumentNullException.ThrowIfNull(run);
        (run.ExitCode, run.Output).ShouldBe(expected);
    }

    /// <summary>Verifies that the command exited with code 0.</summary>
    /// <param name="run">The screened run.</param>
    public static ScreenedRun ShouldSucceed(this ScreenedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Recorded().ShouldSucceed();
        return run;
    }

    /// <summary>Verifies that the command exited with code 0 and reported the given message on failure.</summary>
    /// <param name="run">The screened run.</param>
    /// <param name="userMessage">The message that explains the expectation.</param>
    public static ScreenedRun ShouldSucceed(this ScreenedRun run, string userMessage)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Recorded().ShouldSucceed(userMessage);
        return run;
    }

    /// <summary>Verifies that the command exited with code 0 and wrote nothing to standard error.</summary>
    /// <param name="run">The screened run.</param>
    public static ScreenedRun ShouldSucceedQuietly(this ScreenedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Recorded().ShouldSucceedQuietly();
        return run;
    }

    /// <summary>Verifies the exit code and that standard error contains the text.</summary>
    /// <param name="run">The screened run.</param>
    /// <param name="expectedExitCode">The exit code that the command must return.</param>
    /// <param name="expectedError">Text that standard error must contain.</param>
    public static ScreenedRun ShouldFail(this ScreenedRun run, int expectedExitCode, string expectedError)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Recorded().ShouldFail(expectedExitCode, expectedError);
        return run;
    }

    /// <summary>Verifies the exit code and that standard error contains the text, with a message for the failure.</summary>
    /// <param name="run">The screened run.</param>
    /// <param name="expectedExitCode">The exit code that the command must return.</param>
    /// <param name="expectedError">Text that standard error must contain.</param>
    /// <param name="userMessage">The message that explains the expectation.</param>
    public static ScreenedRun ShouldFail(this ScreenedRun run, int expectedExitCode, string expectedError, string userMessage)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Recorded().ShouldFail(expectedExitCode, expectedError, userMessage);
        return run;
    }
}
