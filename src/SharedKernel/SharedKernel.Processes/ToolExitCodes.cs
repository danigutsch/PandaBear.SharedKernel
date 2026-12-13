namespace SharedKernel.Processes;

/// <summary>
/// The exit codes of the command-line tools. When one run judges several things, it exits with the highest code it reached. A tool may add a code of its own
/// from 3 upwards and documents it.
/// </summary>
public static class ToolExitCodes
{
    /// <summary>The command did what was asked, and everything it checked holds. A preview that changed nothing is a success.</summary>
    public const int Success = 0;

    /// <summary>
    /// The command ran and the answer is no: a difference, a failed check, or a change that was made and did not take full effect. System.CommandLine exits with the same code for an
    /// invalid command line, a canceled command and an unexpected error.
    /// </summary>
    public const int Failed = 1;

    /// <summary>
    /// There is no answer: the command refused to start (invalid input, a missing credential or program, or an account with the wrong rights), or the result
    /// cannot be known (no answer, or one that is not understood). Nothing follows about the state that was asked about.
    /// </summary>
    public const int NoResult = 2;
}
