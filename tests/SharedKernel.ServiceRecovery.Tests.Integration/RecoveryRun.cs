namespace SharedKernel.ServiceRecovery.Tests.Integration;

/// <summary>The exit code and error text of one recovery command invocation.</summary>
/// <param name="ExitCode">The exit code the command returned.</param>
/// <param name="Error">What the command wrote to its error stream.</param>
internal sealed record RecoveryRun(int ExitCode, string Error);
