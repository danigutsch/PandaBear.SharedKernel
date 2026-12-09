namespace SharedKernel.Inventory.Tool;

/// <summary>What a TCP connection to a port showed. A refusal and a missing answer are different: a firewall that drops is not a port that is not listening.</summary>
internal enum ListenerState
{
    /// <summary>The connection was accepted.</summary>
    Open,

    /// <summary>The host answered that nothing listens, with a reset.</summary>
    Refused,

    /// <summary>Nothing answered within the deadline: the port is filtered, or the host is gone.</summary>
    Timeout,

    /// <summary>The network failed in another way, such as no route to the host, so nothing is proven.</summary>
    Error
}
