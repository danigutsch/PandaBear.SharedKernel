using System.CommandLine;
using System.Net;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>
/// Runs a command and turns its expected failures into the exit code of their kind and one escaped line on standard error,
/// followed by a <c>hint:</c> line when a request failed. The exit codes add the values of <c>sysexits.h</c> to
/// <see cref="ToolExitCodes"/>, so that a scheduler can stop retrying a failure that the same inputs repeat.
/// </summary>
internal static class CommandRun
{
    /// <summary>A credential file, a private key or a token file is missing, unreadable or malformed (<c>EX_NOINPUT</c>).</summary>
    public const int Credentials = 66;

    /// <summary>GitHub was not reached, did not answer in time, or cannot serve the request now (<c>EX_TEMPFAIL</c>). A later run may pass.</summary>
    public const int Unreachable = 75;

    /// <summary>GitHub refused the request (<c>EX_NOPERM</c>).</summary>
    public const int Refused = 77;

    /// <summary>An option value, the settings file or the path of the token file is outside the rules (<c>EX_CONFIG</c>).</summary>
    public const int InvalidInput = 78;

    /// <summary>Returns the exit code of a failure of <paramref name="kind"/>.</summary>
    public static int ExitCode(GitHubAppFailure kind) => kind switch
    {
        GitHubAppFailure.InvalidInput => InvalidInput,
        GitHubAppFailure.Credentials => Credentials,
        GitHubAppFailure.Refused => Refused,
        GitHubAppFailure.Unreachable => Unreachable,
        _ => ToolExitCodes.NoResult,
    };

    /// <summary>
    /// Runs <paramref name="action"/>. A <see cref="GitHubAppException"/> exits with <see cref="ExitCode"/> of its
    /// kind, and an input or output error with <see cref="ToolExitCodes.NoResult"/>. The failure is written even when
    /// the command was canceled, so that a failed cleanup is never silent.
    /// </summary>
    public static async Task<int> Execute(ParseResult parseResult, Func<TextWriter, Task<int>> action)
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

            return exception is GitHubAppException failure ? ExitCode(failure.Failure) : ToolExitCodes.NoResult;
        }
    }

    /// <summary>
    /// Says what a failed request usually means and what to check, from its status alone: GitHub's answer is never
    /// repeated, because it can echo the request.
    /// </summary>
    public static string? Hint(GitHubAppException exception) => exception.StatusCode switch
    {
        HttpStatusCode.Unauthorized => "GitHub did not accept the credential. A token is expired or revoked: mint a new one. When minting itself fails this way, the private key is not a key of this App, or the clock is off by more than a minute.",
        HttpStatusCode.Forbidden => "the credential is valid and may not do this: a permission is missing. publish needs a token with contents=write, and workflows=write to change workflow files, and the App must hold each permission that a token asks for. A rate limit answers 403 too.",
        HttpStatusCode.NotFound => "GitHub does not show this to the credential. Check the installation id, that the App is installed on the repository, and that the token names the repository.",
        HttpStatusCode.UnprocessableEntity => "GitHub rejected what the request names. When minting: a repository is outside the installation, or the App does not hold a requested permission. When creating a branch: the base commit is not on the remote.",
        _ when exception.Failure == GitHubAppFailure.Unreachable => "GitHub was not reached or cannot serve the request now; a later run may pass.",
        _ => null,
    };

    /// <summary>Creates the failure of a value that is outside the rules, which exits with <see cref="InvalidInput"/>.</summary>
    public static GitHubAppException Invalid(string message) => new(message) { Failure = GitHubAppFailure.InvalidInput };

    /// <summary>Writes a line with control characters escaped.</summary>
    public static async Task Line(TextWriter output, string text, CancellationToken ct) =>
        await output.WriteLineAsync(ControlCharacters.Escape(text).AsMemory(), ct).ConfigureAwait(false);
}
