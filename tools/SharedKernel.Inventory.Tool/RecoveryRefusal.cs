namespace SharedKernel.Inventory.Tool;

/// <summary>Raised when a recovery check would send a request somewhere other than the declared origin, which it never does.</summary>
internal sealed class RecoveryRefusal : Exception
{
    /// <summary>Initializes the refusal with no message.</summary>
    public RecoveryRefusal()
    {
    }

    /// <summary>Initializes the refusal.</summary>
    /// <param name="message">A fixed sentence that holds no credential and no server text.</param>
    public RecoveryRefusal(string message)
        : base(message)
    {
    }

    /// <summary>Initializes the refusal with its cause.</summary>
    /// <param name="message">A fixed sentence that holds no credential and no server text.</param>
    /// <param name="innerException">The cause.</param>
    public RecoveryRefusal(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
