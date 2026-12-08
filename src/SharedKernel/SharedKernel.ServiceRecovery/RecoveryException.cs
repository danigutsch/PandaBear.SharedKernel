namespace SharedKernel.ServiceRecovery;

/// <summary>Reports a recovery precondition or native operation failure without including credentials or file contents.</summary>
public sealed class RecoveryException : Exception
{
    /// <summary>Creates a recovery failure.</summary>
    public RecoveryException() { }

    /// <summary>Creates a recovery failure with an operator-facing diagnostic.</summary>
    /// <param name="message">A diagnostic safe for the operator's terminal.</param>
    public RecoveryException(string message) : base(message) { }

    /// <summary>Creates a recovery failure with a diagnostic and underlying cause.</summary>
    /// <param name="message">A diagnostic safe for the operator's terminal.</param>
    /// <param name="innerException">The underlying failure.</param>
    public RecoveryException(string message, Exception innerException) : base(message, innerException) { }
}
