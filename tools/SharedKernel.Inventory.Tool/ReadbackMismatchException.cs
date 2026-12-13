namespace SharedKernel.Inventory.Tool;

/// <summary>Raised when an <c>apply</c> was sent and the independent readback still differs from the declaration: the answer is known, and it is no.</summary>
internal sealed class ReadbackMismatchException : InvalidOperationException
{
    /// <summary>Initializes the mismatch with no message.</summary>
    public ReadbackMismatchException()
    {
    }

    /// <summary>Initializes the mismatch.</summary>
    /// <param name="message">A fixed sentence that holds nothing the service said.</param>
    public ReadbackMismatchException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes the mismatch with its cause.</summary>
    /// <param name="message">A fixed sentence that holds nothing the service said.</param>
    /// <param name="innerException">The cause.</param>
    public ReadbackMismatchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
