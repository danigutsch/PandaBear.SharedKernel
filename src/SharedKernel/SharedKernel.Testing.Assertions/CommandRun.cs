namespace SharedKernel.Testing.Assertions;

/// <summary>The recorded outcome of one command invocation: its exit code and the text it wrote.</summary>
/// <remarks>
/// A scenario object returns this from its act method so a test names one result and asserts on it with
/// <see cref="CommandRunShouldAssertionExtensions"/> instead of reading an exit code and two writers separately.
/// </remarks>
public sealed class CommandRun
{
    /// <summary>Creates the outcome of a command invocation.</summary>
    /// <param name="exitCode">The exit code the command returned.</param>
    /// <param name="output">The text the command wrote to standard output.</param>
    /// <param name="error">The text the command wrote to standard error.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/> or <paramref name="error"/> is <see langword="null"/>.</exception>
    public CommandRun(int exitCode, string output, string error)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ExitCode = exitCode;
        Output = output;
        Error = error;
    }

    /// <summary>Gets the exit code the command returned.</summary>
    public int ExitCode { get; }

    /// <summary>Gets the text the command wrote to standard output.</summary>
    public string Output { get; }

    /// <summary>Gets the text the command wrote to standard error.</summary>
    public string Error { get; }
}
