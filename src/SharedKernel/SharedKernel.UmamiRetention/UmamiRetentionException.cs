namespace SharedKernel.UmamiRetention;

/// <summary>A run that refused to start or stopped. The message never holds a row or a connection string.</summary>
public sealed class UmamiRetentionException : InvalidOperationException
{
    /// <summary>Creates the exception with a default message.</summary>
    public UmamiRetentionException() : base("The Umami retention run failed.")
    {
    }

    /// <summary>Creates the exception with the given message.</summary>
    /// <param name="message">The message, which must not hold a row or a secret.</param>
    public UmamiRetentionException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with the given message and cause.</summary>
    /// <param name="message">The message, which must not hold a row or a secret.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public UmamiRetentionException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
