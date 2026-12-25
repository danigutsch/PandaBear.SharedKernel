namespace SharedKernel.Observability.Tests.Unit;

/// <summary>An exception whose full type name grows with its type argument, to exceed the bound of an error type.</summary>
/// <typeparam name="T">The type that lengthens the name.</typeparam>
internal sealed class WideException<T> : Exception
{
    /// <summary>Creates the exception without a message.</summary>
    public WideException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">The message.</param>
    public WideException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with a message and a cause.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public WideException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
