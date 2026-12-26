namespace SharedKernel.Forge;

/// <summary>A <c>git</c> call that failed where the caller needs it to succeed.</summary>
public sealed class GitCommandException : Exception
{
    /// <summary>Creates the failure.</summary>
    public GitCommandException()
        : this("git failed.")
    {
    }

    /// <summary>Creates the failure.</summary>
    /// <param name="message">What failed, with the last lines that <c>git</c> wrote.</param>
    public GitCommandException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the failure.</summary>
    /// <param name="message">What failed.</param>
    /// <param name="innerException">The cause.</param>
    public GitCommandException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
