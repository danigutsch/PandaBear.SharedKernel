namespace SharedKernel.Forge;

/// <summary>A request that the forge refused, or that it did not answer.</summary>
public sealed class ForgeException : Exception
{
    /// <summary>Creates the failure of a request that got no answer.</summary>
    public ForgeException()
        : this("The forge did not answer.")
    {
    }

    /// <summary>Creates the failure of a request that got no answer.</summary>
    /// <param name="message">What failed, without anything the forge answered.</param>
    public ForgeException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the failure of a request that got no answer.</summary>
    /// <param name="message">What failed, without anything the forge answered.</param>
    /// <param name="innerException">The cause.</param>
    public ForgeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the failure of a request that the forge answered with <paramref name="status"/>.</summary>
    /// <param name="message">What failed, without anything the forge answered.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    public ForgeException(string message, int status)
        : base(message) => Status = status;

    /// <summary>Gets the HTTP status of the answer, or <see langword="null"/> when there was none.</summary>
    public int? Status { get; }

    /// <summary>
    /// Gets whether asking again later can help: there was no answer, or the forge failed with a status from 500. Every other
    /// status is an answer about the request, which a second request does not change.
    /// </summary>
    public bool IsTransient => Status is null or >= 500;
}
