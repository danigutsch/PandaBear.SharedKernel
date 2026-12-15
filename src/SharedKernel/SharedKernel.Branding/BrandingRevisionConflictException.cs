namespace SharedKernel.Branding;

/// <summary>
/// Thrown by a revision store when another writer committed the same revision first, so the write lost the race and wrote
/// nothing. The caller reports a failed precondition and never retries a full-state write on its own.
/// </summary>
public sealed class BrandingRevisionConflictException : Exception
{
    /// <summary>Creates the exception.</summary>
    public BrandingRevisionConflictException()
        : base("Branding settings changed by another writer.")
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">The message.</param>
    public BrandingRevisionConflictException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and inner exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public BrandingRevisionConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
