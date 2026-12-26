using System.CommandLine;
using System.Net;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>Runs a command and turns its expected failures into the exit code of their kind and one escaped line on standard error, followed by a <c>hint:</c> line when a request failed.</summary>
internal static class CommandRun
{
    /// <summary>
    /// Runs <paramref name="action"/>. A <see cref="GitHubAppException"/> exits with <see cref="ExitCodes.For"/> of its
    /// kind, and an input or output error with <see cref="ToolExitCodes.NoResult"/>. The failure is written even when
    /// the command was canceled, so that a failed cleanup is never silent.
    /// </summary>
    internal static async Task<int> Execute(ParseResult parseResult, Func<TextWriter, Task<int>> action)
    {
        try
        {
            return await action(parseResult.InvocationConfiguration.Output).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is GitHubAppException or IOException or UnauthorizedAccessException)
        {
            var error = parseResult.InvocationConfiguration.Error;
            await Line(error, exception.Message, CancellationToken.None).ConfigureAwait(false);
            if (exception is GitHubAppException refused && Hint(refused) is { } hint)
            {
                await Line(error, "hint: " + hint, CancellationToken.None).ConfigureAwait(false);
            }

            return exception is GitHubAppException failure ? ExitCodes.For(failure.Failure) : ToolExitCodes.NoResult;
        }
    }

    /// <summary>
    /// Says what a failed request usually means and what to check, from its status alone: GitHub's answer is never
    /// repeated, because it can echo the request.
    /// </summary>
    internal static string? Hint(GitHubAppException exception) => exception.StatusCode switch
    {
        HttpStatusCode.Unauthorized => "GitHub did not accept the credential. A token is expired or revoked: mint a new one. When minting itself fails this way, the private key is not a key of this App, or the clock is off by more than a minute.",
        HttpStatusCode.Forbidden => "the credential is valid and may not do this: a permission is missing. publish needs a token with contents=write, and workflows=write to change workflow files, and the App must hold each permission that a token asks for. A rate limit answers 403 too.",
        HttpStatusCode.NotFound => "GitHub does not show this to the credential. Check the installation id, that the App is installed on the repository, and that the token names the repository.",
        HttpStatusCode.UnprocessableEntity => "GitHub rejected what the request names. When minting: a repository is outside the installation, or the App does not hold a requested permission. When creating a branch: the base commit is not on the remote.",
        _ when exception.Failure == GitHubAppFailure.Unreachable => "GitHub was not reached or cannot serve the request now; a later run may pass.",
        _ => null,
    };

    /// <summary>Creates the failure of a value that is outside the rules, which exits with <see cref="ExitCodes.InvalidInput"/>.</summary>
    internal static GitHubAppException Invalid(string message) => new(message) { Failure = GitHubAppFailure.InvalidInput };

    /// <summary>Writes a line with control characters escaped.</summary>
    internal static async Task Line(TextWriter output, string text, CancellationToken cancellationToken) =>
        await output.WriteLineAsync(ControlCharacters.Escape(text).AsMemory(), cancellationToken).ConfigureAwait(false);
}
