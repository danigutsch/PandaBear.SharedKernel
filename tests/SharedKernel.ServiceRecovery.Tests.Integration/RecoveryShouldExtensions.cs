namespace SharedKernel.ServiceRecovery.Tests.Integration;

/// <summary>Names what the site recovery test expects of a command run and of a repository readback.</summary>
internal static class RecoveryShouldExtensions
{
    /// <summary>Asserts that the command exited with <paramref name="exitCode"/>; a failure shows what the command wrote to its error stream.</summary>
    /// <param name="run">The command run.</param>
    /// <param name="exitCode">The expected exit code.</param>
    public static void ShouldExit(this RecoveryRun run, int exitCode) => run.ExitCode.ShouldBe(exitCode, run.Error);

    /// <summary>Asserts that the site returned the blob that was seeded before the recovery.</summary>
    /// <param name="readback">The repository readback.</param>
    public static void ShouldBeTheSeededRepository(this RepositoryReadback readback) => readback.Blob.ShouldBe(readback.Seeded);
}
