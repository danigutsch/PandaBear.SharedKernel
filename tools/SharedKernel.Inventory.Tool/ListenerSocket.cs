namespace SharedKernel.Inventory.Tool;

/// <summary>One listening TCP socket: the address it is bound to and its port.</summary>
/// <param name="Address">The bound address, with a wildcard written as <c>0.0.0.0</c> or <c>::</c>.</param>
/// <param name="Port">The TCP port.</param>
internal sealed record ListenerSocket(string Address, int Port)
{
    /// <summary>Gets the socket as <c>address:port</c>, with an IPv6 address in brackets.</summary>
    internal string Label => Address.Contains(':', StringComparison.Ordinal) ? $"[{Address}]:{EndpointDeclaration.Number(Port)}" : $"{Address}:{EndpointDeclaration.Number(Port)}";
}
