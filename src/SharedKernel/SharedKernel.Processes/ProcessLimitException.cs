namespace SharedKernel.Processes;

/// <summary>A process went past a limit of its runner other than its time: it wrote more output than the limit allows, or it left its output open after it exited. A process that runs too long is reported with a <see cref="TimeoutException"/>.</summary>
public sealed class ProcessLimitException : InvalidOperationException
{
    /// <summary>Creates the exception without a message.</summary>
    public ProcessLimitException()
    {
    }

    /// <summary>Creates the exception with its message.</summary>
    /// <param name="message">Which limit the process went past.</param>
    public ProcessLimitException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with its message and its cause.</summary>
    /// <param name="message">Which limit the process went past.</param>
    /// <param name="innerException">The cause.</param>
    public ProcessLimitException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
