namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Lets a test name the parts of a command outcome that it reads.</summary>
internal static class CommandRunDeconstructionExtensions
{
    /// <summary>Splits a command outcome into its exit code, standard output and standard error.</summary>
    /// <param name="run">The recorded outcome.</param>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    public static void Deconstruct(this CommandRun run, out int exitCode, out string output, out string error)
    {
        exitCode = run.ExitCode;
        output = run.Output;
        error = run.Error;
    }
}
