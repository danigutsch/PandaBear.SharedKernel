using System.CommandLine;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>Runs a command and turns its expected failures into the exit code of their kind and one escaped line on standard error.</summary>
internal static class CommandRun
{
    /// <summary>
    /// Runs <paramref name="action"/>. A <see cref="GitHubAppException"/> exits with <see cref="ExitCodes.For"/> of its
    /// kind, and an input or output error with <see cref="ToolExitCodes.NoResult"/>.
    /// </summary>
    internal static async Task<int> Execute(ParseResult parseResult, Func<TextWriter, Task<int>> action, CancellationToken cancellationToken)
    {
        try
        {
            return await action(parseResult.InvocationConfiguration.Output).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is GitHubAppException or IOException or UnauthorizedAccessException)
        {
            await parseResult.InvocationConfiguration.Error.WriteLineAsync(ControlCharacters.Escape(exception.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
            return exception is GitHubAppException failure ? ExitCodes.For(failure.Failure) : ToolExitCodes.NoResult;
        }
    }

    /// <summary>Creates the failure of a value that is outside the rules, which exits with <see cref="ExitCodes.InvalidInput"/>.</summary>
    internal static GitHubAppException Invalid(string message) => new(message) { Failure = GitHubAppFailure.InvalidInput };

    /// <summary>Writes a line with control characters escaped.</summary>
    internal static async Task Line(TextWriter output, string text, CancellationToken cancellationToken) =>
        await output.WriteLineAsync(ControlCharacters.Escape(text).AsMemory(), cancellationToken).ConfigureAwait(false);
}
