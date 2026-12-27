namespace SharedKernel.Custody;

/// <summary>An input file was refused for a reason that its reader states. The message names what is wrong with the file and never a path or a value, so <see cref="InputFailure"/> shows it.</summary>
public sealed class InputFileException : IOException
{
    /// <summary>Creates the exception without a message.</summary>
    public InputFileException()
    {
    }

    /// <summary>Creates the exception with its message.</summary>
    /// <param name="message">What failed.</param>
    public InputFileException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with its message and its cause.</summary>
    /// <param name="message">What failed.</param>
    /// <param name="innerException">The cause.</param>
    public InputFileException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
