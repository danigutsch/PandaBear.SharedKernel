namespace SharedKernel.Sandbox.Containers;

/// <summary>How a command in a container ended.</summary>
/// <param name="ExitCode">The exit code, or <see langword="null"/> when the command was stopped at its time limit. 137 usually means that it reached the memory limit.</param>
/// <param name="Output">The end of the standard output.</param>
/// <param name="Error">The end of the standard error.</param>
public sealed record SandboxResult(int? ExitCode, SandboxText Output, SandboxText Error)
{
    /// <summary>Gets a value indicating whether the command ended by itself with exit code 0.</summary>
    public bool Succeeded => ExitCode == 0;

    /// <summary>Gets a value indicating whether the command was stopped at its time limit.</summary>
    public bool TimedOut => ExitCode is null;
}
