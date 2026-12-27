namespace SharedKernel.Processes;

/// <summary>A process could not start: its executable is missing, is not in an absolute <c>PATH</c> directory, or the operating system refused to run it. The message is <c>Failed to start &lt;file&gt;: &lt;reason&gt;</c>, or <c>Failed to start &lt;file&gt;.</c> without a reason.</summary>
public sealed class ProcessStartException : InvalidOperationException
{
    /// <summary>Creates the exception without a message.</summary>
    public ProcessStartException()
    {
    }

    /// <summary>Creates the exception with its message.</summary>
    /// <param name="message">What failed.</param>
    public ProcessStartException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with its message and its cause.</summary>
    /// <param name="message">What failed.</param>
    /// <param name="innerException">The cause.</param>
    public ProcessStartException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
