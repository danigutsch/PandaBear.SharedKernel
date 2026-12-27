namespace SharedKernel.Workstation;

/// <summary>A program of the host ended with a failure. The message names the action and shows what the program wrote; <see cref="StandardError"/> holds that text as the program wrote it.</summary>
internal sealed class GuestProgramException : InvalidOperationException
{
    /// <summary>Creates the exception without a message.</summary>
    public GuestProgramException()
    {
    }

    /// <summary>Creates the exception with its message.</summary>
    /// <param name="message">What failed.</param>
    public GuestProgramException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with its message and its cause.</summary>
    /// <param name="message">What failed.</param>
    /// <param name="innerException">The cause.</param>
    public GuestProgramException(string message, Exception innerException) : base(message, innerException)
    {
    }

    /// <summary>Creates the exception with its message and what the program wrote to its standard error.</summary>
    /// <param name="message">What failed.</param>
    /// <param name="standardError">What the program wrote to its standard error.</param>
    public GuestProgramException(string message, string standardError) : base(message) => StandardError = standardError;

    /// <summary>Gets what the program wrote to its standard error. It is not trusted text.</summary>
    public string StandardError { get; } = string.Empty;
}
