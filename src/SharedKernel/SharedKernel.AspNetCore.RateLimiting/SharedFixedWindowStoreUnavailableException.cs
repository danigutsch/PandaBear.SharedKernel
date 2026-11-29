namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>
/// Thrown by an <see cref="ISharedFixedWindowStore"/> that cannot answer, so the caller decides how the request is admitted.
/// </summary>
public sealed class SharedFixedWindowStoreUnavailableException : Exception
{
    /// <summary>Creates the exception with a default message.</summary>
    public SharedFixedWindowStoreUnavailableException()
        : base("The shared fixed-window store is unavailable.")
    {
    }

    /// <summary>Creates the exception with the given message.</summary>
    /// <param name="message">The message.</param>
    public SharedFixedWindowStoreUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with the given message and the store failure.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The store failure.</param>
    public SharedFixedWindowStoreUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
