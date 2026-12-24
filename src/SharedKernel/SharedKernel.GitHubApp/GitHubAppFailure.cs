namespace SharedKernel.GitHubApp;

/// <summary>What kind of failure a <see cref="GitHubAppException"/> reports, so that a caller can tell one that repeats from one that may pass.</summary>
public enum GitHubAppFailure
{
    /// <summary>None of the other kinds, such as an answer that is not understood or a <c>git</c> call that failed.</summary>
    Other = 0,

    /// <summary>A value that the caller gave is outside the rules. The same value fails again.</summary>
    InvalidInput,

    /// <summary>A credential file, a private key or a token file is missing, unreadable or malformed.</summary>
    Credentials,

    /// <summary>GitHub answered and refused the request, as for a wrong key, a missing permission or an unknown repository.</summary>
    Refused,

    /// <summary>GitHub was not reached, did not answer in time, or answered that it cannot serve the request now (HTTP 408, 429 or 5xx).</summary>
    Unreachable,
}
