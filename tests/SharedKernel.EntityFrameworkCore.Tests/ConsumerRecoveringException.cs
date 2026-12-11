namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// A handler failure that stands for a known, temporary consumer state, such as a projection that is recovering, which
/// the transport tests register as a deferral.
/// </summary>
public sealed class ConsumerRecoveringException : Exception
{
    /// <summary>Creates the exception.</summary>
    public ConsumerRecoveringException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">The message.</param>
    public ConsumerRecoveringException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the failure that caused it.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The failure that caused it.</param>
    public ConsumerRecoveringException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The deferral rule the transport tests register: true only for this exception type.</summary>
    /// <param name="exception">The handler exception.</param>
    /// <returns><see langword="true" /> when <paramref name="exception" /> is a <see cref="ConsumerRecoveringException" />.</returns>
    internal static bool Matches(Exception exception) => exception is ConsumerRecoveringException;
}
