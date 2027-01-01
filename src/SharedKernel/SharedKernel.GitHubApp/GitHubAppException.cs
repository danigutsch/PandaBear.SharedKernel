using System.Net;

namespace SharedKernel.GitHubApp;

/// <summary>
/// A failure of a GitHub App operation. The message never holds key material, a token, or what GitHub answered; a refused
/// request is reported by its status code only.
/// </summary>
public class GitHubAppException : InvalidOperationException
{
    /// <summary>Creates the exception with a default message.</summary>
    public GitHubAppException() : base("The GitHub App operation failed.")
    {
    }

    /// <summary>Creates the exception with the given message.</summary>
    /// <param name="message">The message, which must not hold a secret.</param>
    public GitHubAppException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with the given message and cause.</summary>
    /// <param name="message">The message, which must not hold a secret.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public GitHubAppException(string message, Exception innerException) : base(message, innerException)
    {
    }

    /// <summary>Creates the failure of a value that is outside the rules.</summary>
    internal static GitHubAppException Invalid(string message) => new(message) { Failure = GitHubAppFailure.InvalidInput };

    /// <summary>Gets the status code of the answer when GitHub refused a request, and <see langword="null"/> for any other failure.</summary>
    public HttpStatusCode? StatusCode { get; init; }

    /// <summary>Gets the kind of the failure, which says whether the same call can pass later.</summary>
    public GitHubAppFailure Failure { get; init; }
}
