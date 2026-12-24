using SharedKernel.Processes;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>
/// The exit codes that the tool adds to <see cref="ToolExitCodes"/>, with the values of <c>sysexits.h</c>, so that a
/// scheduler can stop retrying a failure that the same inputs repeat.
/// </summary>
internal static class ExitCodes
{
    /// <summary>A credential file, a private key or a token file is missing, unreadable or malformed (<c>EX_NOINPUT</c>).</summary>
    internal const int Credentials = 66;

    /// <summary>GitHub was not reached, did not answer in time, or cannot serve the request now (<c>EX_TEMPFAIL</c>). A later run may pass.</summary>
    internal const int Unreachable = 75;

    /// <summary>GitHub refused the request (<c>EX_NOPERM</c>).</summary>
    internal const int Refused = 77;

    /// <summary>An option value, the settings file or the path of the token file is outside the rules (<c>EX_CONFIG</c>).</summary>
    internal const int InvalidInput = 78;

    /// <summary>Returns the exit code of a failure of <paramref name="kind"/>.</summary>
    internal static int For(GitHubAppFailure kind) => kind switch
    {
        GitHubAppFailure.InvalidInput => InvalidInput,
        GitHubAppFailure.Credentials => Credentials,
        GitHubAppFailure.Refused => Refused,
        GitHubAppFailure.Unreachable => Unreachable,
        _ => ToolExitCodes.NoResult,
    };
}
