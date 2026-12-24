namespace SharedKernel.GitHubApp;

/// <summary>A publication that stopped at an API failure after it had published some commits.</summary>
public sealed class PublishFailedException : GitHubAppException
{
    /// <summary>Creates the exception with a default message and no published commits.</summary>
    public PublishFailedException() : base("Publishing failed.")
    {
        Published = [];
    }

    /// <summary>Creates the exception with the given message and no published commits.</summary>
    /// <param name="message">The message.</param>
    public PublishFailedException(string message) : base(message)
    {
        Published = [];
    }

    /// <summary>Creates the exception with the given message and cause, and no published commits.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public PublishFailedException(string message, Exception innerException) : base(message, innerException)
    {
        Published = [];
    }

    /// <summary>Creates the exception for a failure after <paramref name="published"/>.</summary>
    /// <param name="message">The message, which must not hold a secret.</param>
    /// <param name="published">The commits that were published before the failure.</param>
    /// <param name="innerException">The failure, whose <see cref="GitHubAppException.StatusCode"/> and <see cref="GitHubAppException.Failure"/> this exception takes over.</param>
    public PublishFailedException(string message, IReadOnlyList<PublishedCommit> published, Exception innerException) : base(message, innerException)
    {
        Published = published;
        StatusCode = (innerException as GitHubAppException)?.StatusCode;
        Failure = (innerException as GitHubAppException)?.Failure ?? GitHubAppFailure.Other;
    }

    /// <summary>Gets the commits that were published before the failure, in order.</summary>
    public IReadOnlyList<PublishedCommit> Published { get; }
}
