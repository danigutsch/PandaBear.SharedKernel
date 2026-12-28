namespace SharedKernel.Secrets;

/// <summary>
/// The exit codes of <see cref="SecretsRepository.Run"/> that do not come from the program. They are the ones that <c>env</c> and <c>timeout</c>
/// use, so a caller can tell most of them from the program's own.
/// </summary>
public static class RunExitCodes
{
    /// <summary>The program was not started, because the request was refused or the value could not be read or decrypted.</summary>
    public const int NotStarted = 125;

    /// <summary>The program was found but cannot be started.</summary>
    public const int CannotStart = 126;

    /// <summary>The program, or the interpreter that it names, does not exist.</summary>
    public const int NotFound = 127;

    /// <summary>The program was killed, because it did not end within <see cref="SystemToolRunner.AttachedGracePeriod"/> after a cancellation.</summary>
    public const int Killed = 137;
}
