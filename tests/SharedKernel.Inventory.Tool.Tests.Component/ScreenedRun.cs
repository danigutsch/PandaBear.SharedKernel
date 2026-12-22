namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The outcome of one command together with what its transcript must not contain.</summary>
/// <param name="exitCode">The exit code.</param>
/// <param name="output">The text that the test reads as output.</param>
/// <param name="error">The text that the test reads as error output.</param>
/// <param name="screening">What was visible to a reader and what must not appear in it.</param>
internal class ScreenedRun(int exitCode, string output, string error, Screening screening)
{
    /// <summary>Gets the exit code.</summary>
    public int ExitCode { get; } = exitCode;

    /// <summary>Gets the output.</summary>
    public string Output { get; } = output;

    /// <summary>Gets the error output.</summary>
    public string Error { get; } = error;

    /// <summary>Gets the output and the error output as one text.</summary>
    public string Transcript => Output + Error;

    /// <summary>Splits the outcome into its exit code and output.</summary>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="output">The output.</param>
    public void Deconstruct(out int exitCode, out string output)
    {
        exitCode = ExitCode;
        output = Output;
    }

    /// <summary>Splits the outcome into its exit code, output and error output.</summary>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="output">The output.</param>
    /// <param name="error">The error output.</param>
    public void Deconstruct(out int exitCode, out string output, out string error)
    {
        exitCode = ExitCode;
        output = Output;
        error = Error;
    }

    /// <summary>Returns the outcome with the error output joined to the output.</summary>
    public ScreenedRun Merged() => new(ExitCode, Output + Error, string.Empty, screening);

    /// <summary>Returns the exit code and both streams as the shared command outcome.</summary>
    public CommandRun Recorded() => new(ExitCode, Output, Error);

    /// <summary>Asserts that no secret, token or private path reached what the command printed.</summary>
    public void ShouldNotLeakSecrets() => screening.ShouldHoldNoSecret();
}
