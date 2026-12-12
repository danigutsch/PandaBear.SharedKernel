namespace SharedKernel.Custody;

/// <summary>Stops a command because a credential or roster that it references cannot be taken from the site's store; the message never holds a value.</summary>
public sealed class CustodyRefusalException : Exception
{
    /// <summary>Creates a refusal without detail.</summary>
    public CustodyRefusalException()
    {
    }

    /// <summary>Creates a refusal with a fixed, value-free message.</summary>
    /// <param name="message">What was refused.</param>
    public CustodyRefusalException(string message) : base(message)
    {
    }

    /// <summary>Creates a refusal with a fixed, value-free message and its cause.</summary>
    /// <param name="message">What was refused.</param>
    /// <param name="innerException">The cause.</param>
    public CustodyRefusalException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
