namespace SharedKernel.Inventory.Tool;

/// <summary>A deliberate refusal to touch the secondary DNS server; its message is the tool's own text and never contains anything the server said.</summary>
internal sealed class DnsRecoveryRefusal : Exception
{
    /// <summary>Creates a refusal with a generic message.</summary>
    public DnsRecoveryRefusal()
        : base("The recovery refused to change the secondary DNS server.")
    {
    }

    /// <summary>Creates a refusal.</summary>
    /// <param name="message">The fixed reason that is printed to the operator.</param>
    public DnsRecoveryRefusal(string message)
        : base(message)
    {
    }

    /// <summary>Creates a refusal that wraps another failure.</summary>
    /// <param name="message">The fixed reason that is printed to the operator.</param>
    /// <param name="innerException">The failure.</param>
    public DnsRecoveryRefusal(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
