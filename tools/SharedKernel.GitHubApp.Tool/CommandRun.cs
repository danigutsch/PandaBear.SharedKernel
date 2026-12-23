using System.CommandLine;
using SharedKernel.InputNormalization;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>Runs a command and turns its expected failures into an exit code and one escaped line on standard error.</summary>
internal static class CommandRun
{
    /// <summary>The exit code of a command that could not do what it was asked.</summary>
    internal const int FailureExitCode = 2;

    /// <summary>The exit code of a check that found a problem.</summary>
    internal const int ProblemExitCode = 1;

    /// <summary>Runs <paramref name="action"/>.</summary>
    internal static async Task<int> Execute(ParseResult parseResult, Func<TextWriter, Task<int>> action, CancellationToken cancellationToken)
    {
        try
        {
            return await action(parseResult.InvocationConfiguration.Output).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is GitHubAppException or IOException or UnauthorizedAccessException)
        {
            await parseResult.InvocationConfiguration.Error.WriteLineAsync(ControlCharacters.Escape(exception.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
            return FailureExitCode;
        }
    }

    /// <summary>Writes a line with control characters escaped.</summary>
    internal static async Task Line(TextWriter output, string text, CancellationToken cancellationToken) =>
        await output.WriteLineAsync(ControlCharacters.Escape(text).AsMemory(), cancellationToken).ConfigureAwait(false);
}
